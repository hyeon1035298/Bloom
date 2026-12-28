using System;
using System.Collections.Generic;

namespace Bloom.App;

/// One answer. Value uses the stored spelling, Text the line breaks a person edits.
internal sealed class FormField
{
    public string Label = "";
    public string Hint = "";
    public string Value = "";
    public int Lines = 1;
    public (string token, string label)[] Inserts = [];
    public bool Optional;
    /// A command or site's keyword becomes required when its body takes input.
    public Func<bool>? KeywordRequired;
    public bool Touched { get; private set; }
    public string? Answer { get; private set; }
    public string? Error { get; private set; }
    /// A shortcut pressed in rather than typed: the keys pressed with Ctrl / Alt / Shift / Win show as "Ctrl+Alt+M".
    public bool Keys;
    /// The cleaned value, or an error to show (and stay on this field).
    public Func<string, (string? value, string? error)>? Check;

    public string Text => Lines == 1 ? Value : Search.UserCommands.SnippetText(Value).ReplaceLineEndings(Environment.NewLine);

    public void Edit(string text)
    {
        Value = Lines == 1 ? text : Engine.SnippetBody(text);
        Touched = true;
        Answer = Error = null;
    }

    public void Validate()
    {
        (Answer, Error) = Check?.Invoke(Value) ?? (Value.Trim(), null);
        if (Answer is null && Error is null) Error = Tr("다시 시도하세요", "Please try again");
    }
}

/// The launcher's editor. Checks run in field order, so a schedule sees the parsed input and a URL suggests a name
/// from the normalized address. A failed save leaves the exact words in all the fields.
internal sealed class FormSpec
{
    public string Title = "";
    public readonly List<FormField> Fields = new();
    public int Step;
    public Mode Back = Mode.Root;
    public string? PreviewTitle;
    public Func<string, string>? Preview;
    public bool Code;
    public bool Closing;
    /// Leaving the first field can fill in the others, but not one the user cleared.
    public Action<FormSpec, int>? Prepare;
    public Action<FormSpec> Done = _ => { };

    public FormField Current => Fields[Math.Clamp(Step, 0, Fields.Count - 1)];

    public string this[int i] => Fields[i].Answer ?? Fields[i].Value;

    public void Suggest()
    {
        if (Prepare is null || Fields[0].Error is not null) return;
        for (int i = 1; i < Fields.Count; i++)
            if (!Fields[i].Touched && Fields[i].Value.Length == 0) Prepare(this, i);
    }

    /// The first field to focus on a failed save, or -1 when every answer is ready.
    public int Review()
    {
        for (int i = 0; i < Fields.Count; i++)
        {
            Fields[i].Validate();
            if (i == 0) Suggest();
        }
        return Fields.FindIndex(field => field.Error is not null);
    }
}
