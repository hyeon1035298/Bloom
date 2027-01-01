using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.Tracing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// Built only by tools/profile-start.ps1. The capture run uses the demo's accounts and tools and a fresh data folder.
/// The profile holds method references, never a trace of arguments, results or paths.
internal static partial class Captures
{
    [ModuleInitializer]
    internal static void RegisterStartupProfile()
    {
        var jit = new StartupMethods();
        Sets.Add("startup-profile", async (host, w, dir) =>
        {
            if (!Paths.IsDev || !host.Opt.Demo) throw new InvalidOperationException("Expected an isolated demo.");
            string before = Environment.GetEnvironmentVariable("BLOOM_START_LIST") ?? throw new InvalidOperationException("Expected the list to bring up to date.");
            PcSwitches.Now = MadeUpPc.WithAll();
            SetHome(UsualHome);
            w.Hide();
            w.Prewarm();
            await w.PrepareFirstHome();
            await Task.Delay(500);

            var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            SummonTrace.Finished += _ => opened.TrySetResult();
            await Task.Run(host.SummonByKey);
            await opened.Task.WaitAsync(TimeSpan.FromSeconds(15));
            w.SetTextForQa("timer");
            await Task.Delay(400);
            if (!w.ResultIdsForQa().Any(id => id.Contains("timer", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("The timer search returned no timer.");
            // Every other block once, so that an arranged home opens on compiled code too.
            SetHome(Home.Kinds.Select((kind, i) => (kind.key, i % 3, 0)));
            w.Go(Mode.Root, "");
            w.Refresh(true);
            await Task.Delay(700);
            foreach (var mode in new[] { Mode.Timers, Mode.Calendar, Mode.Emoji })
            {
                w.Go(mode);
                await Task.Delay(300);
            }
            host.OpenChat(null);
            await Task.Delay(500);
            host.OpenSettings();
            await Task.Delay(1000);
            jit.Dispose();
            jit.Save(Path.Combine(dir, "startup.mibc"), before);
        });
    }

    private sealed class StartupMethods : EventListener
    {
        private readonly ConcurrentQueue<int> methods = new();

        protected override void OnEventSourceCreated(EventSource source)
        {
            if (source.Name == "Microsoft-Windows-DotNETRuntime") EnableEvents(source, EventLevel.Verbose, (EventKeywords)0x10);
        }

        protected override void OnEventWritten(EventWrittenEventArgs e)
        {
            // MethodJittingStarted: the method definition token and its declaring type.
            if (e.EventId == 145 && e.Payload is { Count: >= 5 } data && data[2] is uint token && token >> 24 == 6
                && data[4] is string type && type.StartsWith("Bloom.", StringComparison.Ordinal)) methods.Enqueue((int)token);
        }

        /// The methods this run compiled, and those of the list `before` that are still there: a start with real logs, tools
        /// and settings runs some that the demo never reaches.
        public void Save(string path, string before)
        {
            // MIBC is a zipped assembly. Its dictionary names one group per set of assemblies. The group's IL
            // names the methods for crossgen2 to compile, not code to execute. Of generic instantiations only the ones
            // the list has already are in it.
            var profile = new PersistedAssemblyBuilder(new AssemblyName("startup"), typeof(object).Assembly);
            var module = profile.DefineDynamicModule("startup");
            MethodBuilder Global(string name) => module.DefineGlobalMethod(name, MethodAttributes.Public | MethodAttributes.Static, typeof(void), System.Type.EmptyTypes);
            var directory = Global("AssemblyDictionary").GetILGenerator();
            var groups = new Dictionary<string, ILGenerator>();
            var app = typeof(Captures).Module;
            var compiled = methods.Distinct().Select(token => app.ResolveMethod(token)).OfType<MethodBase>().ToList();
            if (compiled.Count == 0) throw new InvalidOperationException("No Bloom JIT events.");
            foreach (var method in Listed(before).Concat(compiled).Distinct())
            {
                if (method.ContainsGenericParameters || method.DeclaringType is not { } type) continue;
                if (type.FullName?.StartsWith(typeof(Captures).FullName!, StringComparison.Ordinal) == true) continue;
                string assemblies = type.Module == app ? "Bloom;" : type.Assembly.GetName().Name + ";Bloom;";
                if (!groups.TryGetValue(assemblies, out var il))
                {
                    var group = Global("Group_" + assemblies.TrimEnd(';').Replace(';', '_'));
                    directory.Emit(OpCodes.Ldstr, assemblies);
                    directory.Emit(OpCodes.Ldtoken, group);
                    directory.Emit(OpCodes.Pop);
                    groups[assemblies] = il = group.GetILGenerator();
                }
                // The constructor overload of Emit only accepts calls. A profile needs the member token itself.
                if (method is ConstructorInfo ctor) il.Emit(OpCodes.Ldtoken, module.GetMethodMetadataToken(ctor));
                else il.Emit(OpCodes.Ldtoken, (MethodInfo)method);
                il.Emit(OpCodes.Pop);
            }
            directory.Emit(OpCodes.Ret);
            foreach (var il in groups.Values) il.Emit(OpCodes.Ret);
            module.CreateGlobalFunctions();
            using var bytes = new MemoryStream();
            profile.Save(bytes);
            MarkStatic(bytes);
            using var file = File.Create(path);
            using var zip = new ZipArchive(file, ZipArchiveMode.Create);
            using var entry = zip.CreateEntry("startup.mibc.dll").Open();
            bytes.WriteTo(entry);
        }

        /// The builder refers to every constructor as an instance one, and crossgen2 finds no static constructor that way.
        /// These get the signature of the list's own methods, which are static, take nothing and return nothing as well.
        private static void MarkStatic(MemoryStream list)
        {
            list.Position = 0;
            using var image = new PEReader(list, PEStreamOptions.LeaveOpen);
            var names = image.GetMetadataReader();
            byte[] signature = BitConverter.GetBytes(MetadataTokens.GetHeapOffset(names.GetMethodDefinition(names.MethodDefinitions.First()).Signature));
            int size = names.GetHeapSize(HeapIndex.Blob) > ushort.MaxValue ? 4 : 2; // of the signature, a row's last column
            int end = image.PEHeaders.MetadataStartOffset + names.GetTableMetadataOffset(TableIndex.MemberRef);
            foreach (var handle in names.MemberReferences)
            {
                end += names.GetTableRowSize(TableIndex.MemberRef);
                if (names.GetString(names.GetMemberReference(handle).Name) == ".cctor") signature.AsSpan(0, size).CopyTo(list.GetBuffer().AsSpan(end - size));
            }
        }

        /// The methods a list names that this build has.
        private static List<MethodBase> Listed(string path)
        {
            using var bytes = new MemoryStream();
            using (var zip = ZipFile.OpenRead(path))
            using (var entry = zip.Entries[0].Open()) entry.CopyTo(bytes);
            var module = Assembly.Load(bytes.ToArray()).ManifestModule;
            bytes.Position = 0;
            using var image = new PEReader(bytes);
            var names = image.GetMetadataReader();
            var listed = new List<MethodBase>();
            foreach (var group in module.GetMethods().Where(m => m.Name.StartsWith("Group_", StringComparison.Ordinal)))
            {
                byte[] il = group.GetMethodBody()!.GetILAsByteArray()!;
                for (int at = 0; at + 6 <= il.Length; at += 6) // ldtoken and its method, pop
                    if (Method(BitConverter.ToInt32(il, at + 1)) is { } method) listed.Add(method);
            }
            return listed;

            MethodBase? Method(int token)
            {
                try
                {
                    // older lists have a static constructor as an instance one, which is not found
                    if (MetadataTokens.Handle(token) is { Kind: HandleKind.MemberReference } handle
                        && names.GetMemberReference((MemberReferenceHandle)handle) is var member && names.GetString(member.Name) == ".cctor")
                        return module.ResolveType(MetadataTokens.GetToken(member.Parent)).TypeInitializer;
                    return module.ResolveMethod(token);
                }
                catch (Exception e) when (e is MissingMemberException or TypeLoadException or FileNotFoundException or ArgumentException)
                {
                    return null; // no longer in the source
                }
            }
        }
    }
}
