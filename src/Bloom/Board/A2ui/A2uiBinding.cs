using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bloom.Board.A2ui;

/// Turns a wire value into the value it stands for: a literal as it is ("@@key" unescaped to "@key"), {"@path": p}
/// as the data at p (relative paths from the scope), {"@call": f, "args": {...}} as f's result. Also the protocol's
/// coercions: any value to a boolean and to a ValidationResult.
internal static class A2uiBinding
{
    /// The resolved value, as new nodes the caller owns.
    public static JsonNode? Resolve(JsonNode? raw, A2uiScope scope, int depth = 0)
    {
        switch (raw)
        {
            case JsonObject binding when binding.ContainsKey("@path"):
                string path = A2uiJson.AsString(binding["@path"]) ?? throw new A2uiException(A2uiErrorKind.Expression, "A data binding's \"@path\" must be a string.");
                return A2uiJson.Clone(A2uiPointer.Get(scope.Data, scope.Absolute(path)));
            case JsonObject call when call.ContainsKey("@call"):
                return Call(call, scope, depth + 1);
            case JsonObject obj:
                var result = new JsonObject();
                foreach (var (key, value) in obj) result[Unescape(key)] = Resolve(value, scope, depth);
                return result;
            case JsonArray list:
                var items = new JsonArray();
                foreach (var item in list) items.Add(Resolve(item, scope, depth));
                return items;
            default:
                return A2uiJson.Clone(raw);
        }
    }

    /// "@@x" is the literal key "@x".
    public static string Unescape(string key) => key.StartsWith("@@", System.StringComparison.Ordinal) ? key[1..] : key;

    /// Runs a function call. `depth` counts the calls this one sits inside, up to MaxExpressionDepth.
    public static JsonNode? Call(JsonObject call, A2uiScope scope, int depth)
    {
        if (depth > A2uiLimits.MaxExpressionDepth)
        {
            throw new A2uiException(A2uiErrorKind.Expression, $"Function calls nest deeper than {A2uiLimits.MaxExpressionDepth}.");
        }
        string name = A2uiJson.AsString(call["@call"]) ?? throw new A2uiException(A2uiErrorKind.Expression, "\"@call\" must be a string.");
        var args = call["args"] as JsonObject ?? [];
        if (name == A2uiSchema.IndexFunction)
        {
            if (scope.Index is not int index)
            {
                throw new A2uiException(A2uiErrorKind.Expression, "@index function can only be evaluated inside a collection template iteration scope.");
            }
            double offset = A2uiJson.TryNumber(Resolve(args["offset"], scope, depth), out double n) ? n : 0;
            return A2uiJson.Number(index + offset);
        }
        var schema = new A2uiSchema(scope.Catalogs, scope.Catalog, strict: true);
        var catalog = schema.CatalogFor(call, name, "");
        if (!catalog.Functions.TryGetValue(name, out var info))
        {
            throw new A2uiException(A2uiErrorKind.Expression, $"Unrecognized function '{name}' in catalog '{catalog.Id}'.");
        }
        if (!info.RendererMayCall) throw new A2uiException(A2uiErrorKind.Expression, $"Function '{name}' cannot be called by renderer.");
        if (info.RequiresUserActivation && !scope.UserActivation)
        {
            throw new A2uiException(A2uiErrorKind.Expression, $"Function '{name}' runs only from a user action, such as pressing a button.");
        }
        if (scope.CheckArgs)
        {
            try
            {
                schema.CheckCall(call, "");
            }
            catch (A2uiException e) when (e.Error.Kind == A2uiErrorKind.Validation)
            {
                throw new A2uiException(A2uiErrorKind.Expression, $"Function '{name}': {e.Error.Message}");
            }
        }
        var inner = scope with { Catalog = catalog };
        if (name == "formatString") return FormatTemplate(A2uiJson.ToText(Resolve(args["value"], scope, depth)), inner, depth);
        var resolved = new JsonObject();
        foreach (var (key, value) in args) resolved[key] = Resolve(value, scope, depth);
        return A2uiFunctions.Invoke(name, resolved, inner);
    }

    /// A formatString template with each `${...}` replaced by its value's text. Calls inside resolve to the
    /// catalog the formatString call resolved to (`scope.Catalog`), and their arguments are checked.
    public static string FormatTemplate(string template, A2uiScope scope, int depth)
    {
        var text = new StringBuilder();
        var checkedScope = scope with { CheckArgs = true };
        foreach (var part in A2uiFormatString.Parse(template)) text.Append(A2uiJson.ToText(EvaluatePart(part, checkedScope, depth)));
        return text.ToString();
    }

    private static JsonNode? EvaluatePart(JsonNode? part, A2uiScope scope, int depth)
    {
        if (part is JsonObject obj && obj.ContainsKey("call")) return Call(ToWire(obj)!.AsObject(), scope, depth + 1);
        if (part is JsonObject binding && A2uiJson.AsString(binding["path"]) is { } path)
        {
            return A2uiJson.Clone(A2uiPointer.Get(scope.Data, scope.Absolute(path)));
        }
        return A2uiJson.Clone(part);
    }

    /// A parsed template part in wire form ({"path"} to {"@path"}, {"call", "args"} to {"@call", "args"}).
    private static JsonNode? ToWire(JsonNode? part)
    {
        if (part is not JsonObject obj) return A2uiJson.Clone(part);
        if (A2uiJson.AsString(obj["path"]) is { } path) return new JsonObject { ["@path"] = path };
        var args = new JsonObject();
        if (obj["args"] is JsonObject parsedArgs)
        {
            foreach (var (key, value) in parsedArgs) args[key] = ToWire(value);
        }
        return new JsonObject { ["@call"] = A2uiJson.AsString(obj["call"]), ["args"] = args };
    }

    /// The protocol's boolean coercion: booleans as they are, the strings "true"/"false" in any case, other strings
    /// false, 0 false and other numbers true, null false, a ValidationResult its boolean `valid`, other objects and
    /// lists false.
    public static bool ToBool(JsonNode? value)
    {
        switch (A2uiJson.KindOf(value))
        {
            case JsonValueKind.True:
                return true;
            case JsonValueKind.String:
                return string.Equals(value!.GetValue<string>(), "true", System.StringComparison.OrdinalIgnoreCase);
            case JsonValueKind.Number:
                return A2uiJson.TryNumber(value, out double n) && n != 0 && !double.IsNaN(n);
            case JsonValueKind.Object:
                return A2uiJson.KindOf(value!["valid"]) == JsonValueKind.True;
            default:
                return false;
        }
    }

    /// A ValidationResult for any value: one with a boolean `valid` as it is (one whose `valid` is not a boolean
    /// fails), anything else {"valid": ToBool(value)}.
    public static JsonObject ToValidationResult(JsonNode? value)
    {
        if (value is JsonObject obj && obj.ContainsKey("valid"))
        {
            var kind = A2uiJson.KindOf(obj["valid"]);
            if (kind is JsonValueKind.True or JsonValueKind.False) return obj.DeepClone().AsObject();
            return new JsonObject { ["valid"] = false };
        }
        return new JsonObject { ["valid"] = ToBool(value) };
    }
}
