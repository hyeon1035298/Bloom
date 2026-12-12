using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Bloom.Board.OpenUi;

/// The built-in functions and actions (spec/language.md, sections 3.4 and 6.3) and the reserved call forms. Built-in
/// functions coerce their own arguments with toNumber and never fail.
internal static class OpenUiBuiltins
{
    public const string ActionCall = "Action";
    public const string QueryCall = "Query";
    public const string MutationCall = "Mutation";
    public const string Each = "Each";
    public const string Run = "Run";
    public const string ToAssistant = "ToAssistant";
    public const string OpenUrl = "OpenUrl";
    public const string Set = "Set";
    public const string Reset = "Reset";

    private const string Descending = "desc";
    private const string Contains = "contains";

    /// Built-in functions with their parameter names, in the reference library's order.
    private static readonly (string Name, string[] Params)[] Functions =
    [
        ("Count", ["array"]), ("First", ["array"]), ("Last", ["array"]), ("Sum", ["numbers"]), ("Avg", ["numbers"]),
        ("Min", ["numbers"]), ("Max", ["numbers"]), ("Sort", ["array", "field", "direction"]),
        ("Filter", ["array", "field", "operator", "value"]), ("Round", ["number", "decimals"]), ("Abs", ["number"]),
        ("Floor", ["number"]), ("Ceil", ["number"]), (Each, ["array", "varName", "template"]),
    ];

    /// Built-in actions with their parameter names; the lazy ones name their targets instead of evaluating them.
    private static readonly (string Name, string[] Params, bool Lazy)[] Steps =
    [
        (Run, ["ref"], true), (ToAssistant, ["message", "context"], false), (OpenUrl, ["url"], false),
        (Set, ["variable", "value"], true), (Reset, ["variable"], true),
    ];

    /// Every built-in call by name: the base of each library's call registry.
    public static readonly IReadOnlyDictionary<string, OpenUiCallDef> Calls = BuildCalls();

    private static Dictionary<string, OpenUiCallDef> BuildCalls()
    {
        static OpenUiParam[] Named(string[] names) => names.Select(n => new OpenUiParam(n, false, false, OpenUiValue.Null, null)).ToArray();
        var calls = new Dictionary<string, OpenUiCallDef>(StringComparer.Ordinal);
        foreach (var (name, ps) in Functions) calls[name] = new OpenUiCallDef(OpenUiCallKind.Function, Named(ps), true, name == Each);
        foreach (var (name, ps, lazy) in Steps) calls[name] = new OpenUiCallDef(OpenUiCallKind.Action, Named(ps), true, lazy);
        calls[ActionCall] = new OpenUiCallDef(OpenUiCallKind.Action, [new OpenUiParam("steps", true, false, OpenUiValue.Null, null)], true, true);
        return calls;
    }

    /// A built-in function, a built-in action, or Action.
    public static bool IsBuiltinCall(string name) => Calls.ContainsKey(name);

    /// A built-in action or Action.
    public static bool IsBuiltinStep(string name) => Calls.TryGetValue(name, out var def) && def.Kind == OpenUiCallKind.Action;

    /// Query or Mutation: statement forms, not calls.
    public static bool IsReservedCall(string name) => name is QueryCall or MutationCall;

    /// Runs an eager built-in function on its evaluated arguments (missing ones are null).
    public static OpenUiValue Call(string name, IReadOnlyDictionary<string, OpenUiValue> args)
    {
        OpenUiValue Arg(string key) => args.TryGetValue(key, out var v) ? v : OpenUiValue.Null;
        var array = Arg("array");
        var numbers = Arg("numbers");
        switch (name)
        {
            case "Count":
                return OpenUiValue.Num(array.Kind == OpenUiValueKind.Array ? array.Items.Count : 0);
            case "First":
                return array.Kind == OpenUiValueKind.Array && array.Items.Count > 0 ? array.Items[0] : OpenUiValue.Null;
            case "Last":
                return array.Kind == OpenUiValueKind.Array && array.Items.Count > 0 ? array.Items[^1] : OpenUiValue.Null;
            case "Sum":
                return OpenUiValue.Num(numbers.Kind == OpenUiValueKind.Array ? Sum(numbers.Items) : 0);
            case "Avg":
                return OpenUiValue.Num(numbers.Kind == OpenUiValueKind.Array && numbers.Items.Count > 0 ? Sum(numbers.Items) / numbers.Items.Count : 0);
            case "Min":
            case "Max":
                if (numbers.Kind != OpenUiValueKind.Array || numbers.Items.Count == 0) return OpenUiValue.Zero;
                double acc = OpenUiCoercion.ToNumber(numbers.Items[0]);
                foreach (var item in numbers.Items) acc = name == "Min" ? Math.Min(acc, OpenUiCoercion.ToNumber(item)) : Math.Max(acc, OpenUiCoercion.ToNumber(item));
                return OpenUiValue.Num(acc);
            case "Sort":
                return Sort(array, Arg("field"), Arg("direction"));
            case "Filter":
                return Filter(array, Arg("field"), Arg("operator"), Arg("value"));
            case "Round":
                var decimals = Arg("decimals");
                double factor = Math.Pow(10, decimals.IsNull ? 0 : OpenUiCoercion.ToNumber(decimals));
                return Elementwise(Arg("number"), n => OpenUiCoercion.JsRound(n * factor) / factor);
            case "Abs":
                return Elementwise(Arg("number"), Math.Abs);
            case "Floor":
                return Elementwise(Arg("number"), Math.Floor);
            case "Ceil":
                return Elementwise(Arg("number"), Math.Ceiling);
            default:
                return OpenUiValue.Null;
        }
    }

    private static double Sum(IReadOnlyList<OpenUiValue> items)
    {
        double sum = 0;
        foreach (var item in items) sum += OpenUiCoercion.ToNumber(item);
        return sum;
    }

    /// A number, or each element of a list (nested lists too) as a list of the same shape.
    private static OpenUiValue Elementwise(OpenUiValue value, Func<double, double> fn) =>
        value.Kind == OpenUiValueKind.Array
            ? OpenUiValue.Array(value.Items.Select(item => Elementwise(item, fn)).ToArray())
            : OpenUiValue.Num(fn(OpenUiCoercion.ToNumber(value)));

    /// A field by dot path ("customer.name") on objects and arrays; null when any step is missing.
    public static OpenUiValue ResolveField(OpenUiValue value, string path)
    {
        if (path.Length == 0) return OpenUiValue.Null;
        foreach (string part in path.Split('.'))
        {
            if (value.IsNull) return OpenUiValue.Null;
            value = Property(value, part);
        }
        return value;
    }

    /// JavaScript property access `value[field]` for a field path step: an object's field, an array's item by index
    /// or its length, a string's length; otherwise null. (The language's `a.b` on an array plucks instead.)
    public static OpenUiValue Property(OpenUiValue value, string field)
    {
        switch (value.Kind)
        {
            case OpenUiValueKind.Object:
                return value.Field(field);
            case OpenUiValueKind.Array:
                if (field == "length") return OpenUiValue.Num(value.Items.Count);
                return int.TryParse(field, NumberStyles.None, CultureInfo.InvariantCulture, out int i) && i < value.Items.Count
                    && OpenUiCoercion.NumberToString(i) == field ? value.Items[i] : OpenUiValue.Null;
            case OpenUiValueKind.String:
                return field == "length" ? OpenUiValue.Num(value.Text!.Length) : OpenUiValue.Null;
            default:
                return OpenUiValue.Null;
        }
    }

    private static bool IsNumeric(OpenUiValue v) =>
        v.Kind == OpenUiValueKind.Number || (v.Kind == OpenUiValueKind.String && v.Text!.Length > 0 && !double.IsNaN(OpenUiCoercion.StringToNumber(v.Text)));

    /// A stable sort on a field (the elements themselves for ""): as numbers when both sides are numeric, otherwise by
    /// their text (null as "") in the runtime's locale collation, like localeCompare with no arguments.
    private static OpenUiValue Sort(OpenUiValue array, OpenUiValue field, OpenUiValue direction)
    {
        if (array.Kind != OpenUiValueKind.Array) return array;
        string f = field.IsNull ? "" : OpenUiCoercion.ToJsString(field);
        bool desc = !direction.IsNull && OpenUiCoercion.ToJsString(direction) == Descending;
        var collation = CultureInfo.InvariantCulture.CompareInfo;
        int Compare(OpenUiValue a, OpenUiValue b)
        {
            var av = f.Length > 0 ? ResolveField(a, f) : a;
            var bv = f.Length > 0 ? ResolveField(b, f) : b;
            int cmp;
            if (IsNumeric(av) && IsNumeric(bv))
            {
                double diff = OpenUiCoercion.ToNumber(av) - OpenUiCoercion.ToNumber(bv);
                cmp = double.IsNaN(diff) ? 0 : Math.Sign(diff);
            }
            else
            {
                cmp = collation.Compare(av.IsNull ? "" : OpenUiCoercion.ToJsString(av), bv.IsNull ? "" : OpenUiCoercion.ToJsString(bv), CompareOptions.None);
            }
            return desc ? -cmp : cmp;
        }
        return OpenUiValue.Array(array.Items.OrderBy(x => x, Comparer<OpenUiValue>.Create(Compare)).ToArray());
    }

    /// Keeps the elements whose field satisfies `op value`: == and != loosely, the comparisons with toNumber,
    /// `contains` as a case-sensitive substring. A missing op is ==, an unknown one matches nothing.
    private static OpenUiValue Filter(OpenUiValue array, OpenUiValue field, OpenUiValue op, OpenUiValue value)
    {
        if (array.Kind != OpenUiValueKind.Array) return OpenUiValue.EmptyArray;
        string f = field.IsNull ? "" : OpenUiCoercion.ToJsString(field);
        string o = op.IsNull ? "==" : OpenUiCoercion.ToJsString(op);
        bool Keep(OpenUiValue item)
        {
            var v = f.Length > 0 ? ResolveField(item, f) : item;
            return o switch
            {
                "==" => OpenUiCoercion.LooselyEquals(v, value),
                "!=" => !OpenUiCoercion.LooselyEquals(v, value),
                ">" => OpenUiCoercion.ToNumber(v) > OpenUiCoercion.ToNumber(value),
                "<" => OpenUiCoercion.ToNumber(v) < OpenUiCoercion.ToNumber(value),
                ">=" => OpenUiCoercion.ToNumber(v) >= OpenUiCoercion.ToNumber(value),
                "<=" => OpenUiCoercion.ToNumber(v) <= OpenUiCoercion.ToNumber(value),
                Contains => (v.IsNull ? "" : OpenUiCoercion.ToJsString(v)).Contains(value.IsNull ? "" : OpenUiCoercion.ToJsString(value), StringComparison.Ordinal),
                _ => false,
            };
        }
        return OpenUiValue.Array(array.Items.Where(Keep).ToArray());
    }
}
