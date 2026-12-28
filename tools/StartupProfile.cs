using System;
using System.Collections.Concurrent;
using System.Diagnostics.Tracing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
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
            jit.Save(Path.Combine(dir, "startup.mibc"));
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

        public void Save(string path)
        {
            // MIBC is a zipped assembly. Its dictionary names one group per set of assemblies. The group's IL
            // names the methods for crossgen2 to compile, not code to execute. Leave generic instantiations to JIT.
            var profile = new PersistedAssemblyBuilder(new AssemblyName("startup"), typeof(object).Assembly);
            var module = profile.DefineDynamicModule("startup");
            MethodBuilder Global(string name) => module.DefineGlobalMethod(name, MethodAttributes.Public | MethodAttributes.Static, typeof(void), System.Type.EmptyTypes);
            var group = Global("Group_Bloom");
            var directory = Global("AssemblyDictionary").GetILGenerator();
            directory.Emit(OpCodes.Ldstr, "Bloom;");
            directory.Emit(OpCodes.Ldtoken, group);
            directory.Emit(OpCodes.Pop);
            directory.Emit(OpCodes.Ret);
            var il = group.GetILGenerator();
            int count = 0;
            foreach (int token in methods.Distinct())
            {
                var method = typeof(Captures).Module.ResolveMethod(token);
                if (method is null || method.ContainsGenericParameters) continue;
                if (method.DeclaringType?.FullName?.StartsWith(typeof(Captures).FullName!, StringComparison.Ordinal) == true) continue;
                // The constructor overload of Emit only accepts calls. A profile needs the member token itself.
                if (method is ConstructorInfo ctor) il.Emit(OpCodes.Ldtoken, module.GetMethodMetadataToken(ctor));
                else il.Emit(OpCodes.Ldtoken, (MethodInfo)method);
                il.Emit(OpCodes.Pop);
                count++;
            }
            if (count == 0) throw new InvalidOperationException("No Bloom JIT events.");
            il.Emit(OpCodes.Ret);
            module.CreateGlobalFunctions();
            using var bytes = new MemoryStream();
            profile.Save(bytes);
            using var file = File.Create(path);
            using var zip = new ZipArchive(file, ZipArchiveMode.Create);
            using var entry = zip.CreateEntry("startup.mibc.dll").Open();
            bytes.WriteTo(entry);
        }
    }
}
