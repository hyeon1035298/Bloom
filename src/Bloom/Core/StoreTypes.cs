using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Bloom.Core;

/// Build the accessors for the stores read on startup. Other types, including private records and plug-in
/// payloads, still use the same reflection contracts as a call without a generated context.
[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(Settings))]
[JsonSerializable(typeof(Usage))]
[JsonSerializable(typeof(Usage.Entry), TypeInfoPropertyName = "UsageEntry")]
[JsonSerializable(typeof(QueryMemory))]
[JsonSerializable(typeof(Favorites))]
[JsonSerializable(typeof(Favorites.Entry), TypeInfoPropertyName = "FavoriteEntry")]
[JsonSerializable(typeof(List<Favorites.Entry>), TypeInfoPropertyName = "FavoriteEntries")]
[JsonSerializable(typeof(AppNames))]
[JsonSerializable(typeof(HiddenResults))]
[JsonSerializable(typeof(HiddenResults.Entry), TypeInfoPropertyName = "HiddenEntry")]
[JsonSerializable(typeof(List<HiddenResults.Entry>), TypeInfoPropertyName = "HiddenEntries")]
[JsonSerializable(typeof(Search.Quicklinks))]
[JsonSerializable(typeof(Search.UserCommands))]
[JsonSerializable(typeof(Timers))]
[JsonSerializable(typeof(Notes))]
[JsonSerializable(typeof(ColorBook))]
[JsonSerializable(typeof(Clip.ClipFile))]
internal sealed partial class StoreTypes : JsonSerializerContext
{
    internal static readonly IJsonTypeInfoResolver Resolver = JsonTypeInfoResolver.Combine(new Generated(), new DefaultJsonTypeInfoResolver());

    private sealed class Generated : IJsonTypeInfoResolver
    {
        // An omitted init property must keep its initializer (PreviousHome.Split is 0.5, not zero).
        public JsonTypeInfo? GetTypeInfo(Type type, JsonSerializerOptions options) =>
            type == typeof(PreviousHome) ? null : ((IJsonTypeInfoResolver)Default).GetTypeInfo(type, options);
    }
}
