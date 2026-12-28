using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Bloom.Lab;

namespace Bloom.Ui;

/// The engine's questions of a mode, asked once for the whole Bloom run (its version is fixed by this build, so they never
/// change): every start waits on the same load, and one that failed is asked again. UI thread only.
internal static class TypeQaIntake
{
    private static readonly Dictionary<string, Task<TypeQaQuestions>> Loads = new(StringComparer.Ordinal);

    public static Task<TypeQaQuestions> Load(string mode)
    {
        if (Loads.TryGetValue(mode, out var load) && !load.IsFaulted && !load.IsCanceled) return load;
        return Loads[mode] = TypeQaEngine.Questions(mode, default);
    }
}
