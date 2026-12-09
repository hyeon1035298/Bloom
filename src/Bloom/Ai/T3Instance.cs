using System.Collections.Generic;

namespace Bloom.Ai;

/// One provider instance in T3 Code's settings (`providerInstances.<id>`): its driver (claudeAgent, codex, antigravity…),
/// whether it is on (`enabled`, on when left out), whether T3 may count its usage (`usageAccess`, "allowed"), the folder
/// it runs in (`config.homePath`) and the variables it starts with (`environment`). Nothing else of the entry is kept.
internal sealed record T3Instance(string Id, string Driver, bool Enabled, string? UsageAccess, string? HomePath, IReadOnlyDictionary<string, string> Environment);
