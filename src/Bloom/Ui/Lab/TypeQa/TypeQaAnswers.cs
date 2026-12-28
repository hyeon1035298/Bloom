using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Bloom.Lab;

namespace Bloom.Ui;

/// The answers given so far to the engine's questions and the lines each question is answered on in the right column: one
/// of several, any of several, typed text or a picture. A pick is told by Picked (it can bring other questions), a typed
/// change by Typed.
internal sealed class TypeQaAnswers(ILabHost host)
{
    private const string BodyFlag = "--body";
    private const double TextLeast = 66, TextMost = 150;

    private readonly Dictionary<string, string> given = new(StringComparer.Ordinal);
    private readonly Dictionary<string, StudioText> fields = new(StringComparer.Ordinal);
    private string? read; // what OCR last put in as the text: replaced again only while it is unedited

    public event Action? Picked;

    public event Action? Typed;

    public IReadOnlyDictionary<string, string> Given => given;

    public string this[string id] => given.GetValueOrDefault(id, "");

    /// The question's lines: its words, then what it is answered with.
    public UIElement[] Lines(TypeQaQuestion q)
    {
        var words = StudioProps.Words(q.Text);
        words.Margin = new Thickness(0, 0, 0, 7);
        return q.Kind switch
        {
            TypeQaQuestion.Choice => [words, .. q.Options.Select(o => One(q, o))],
            TypeQaQuestion.Multi => [words, .. q.Options.Select(o => Any(q, o))],
            _ when q.Id == TypeQaArgs.TextId => [words, Field(q, Tr("한 줄에 글줄 하나", "One text line per line"), lines: true), .. FromOcr()],
            _ when q.Flag == BodyFlag => [words, Body(q)],
            _ => [words, Field(q, q.Note ?? "", lines: false)],
        };
    }

    private StudioCheck One(TypeQaQuestion q, TypeQaOption o)
    {
        var line = new StudioCheck(this[q.Id] == o.Value, o.Label, tip: o.Description, one: true);
        line.Ticked += _ =>
        {
            given[q.Id] = o.Value;
            Picked?.Invoke();
        };
        return line;
    }

    private StudioCheck Any(TypeQaQuestion q, TypeQaOption o)
    {
        var picked = TypeQaArgs.Picked(this[q.Id]);
        var line = new StudioCheck(picked.Contains(o.Value), o.Label, tip: o.Description);
        line.Ticked += on =>
        {
            if (on)
            {
                picked.Add(o.Value);
                // a pair the engine says can't go together: the newly picked one wins
                foreach (var (a, b) in q.Exclusive)
                    if (a == o.Value) picked.Remove(b);
                    else if (b == o.Value) picked.Remove(a);
            }
            else picked.Remove(o.Value);
            given[q.Id] = string.Join(TypeQaArgs.Separator, q.Options.Select(x => x.Value).Where(picked.Contains));
            Picked?.Invoke();
        };
        return line;
    }

    /// A typed answer's field: the same one each time the column is made again, so it can be typed in meanwhile.
    private StudioText Field(TypeQaQuestion q, string hint, bool lines)
    {
        if (fields.TryGetValue(q.Id, out var f))
        {
            if (f.Parent is Panel was) was.Children.Remove(f);
            return f;
        }
        f = new StudioText(this[q.Id], hint, lines ? TextLeast : StudioText.OneLine, lines ? TextMost : StudioText.OneLine, _ => { }, lines, q.Text);
        f.Typed += () =>
        {
            given[q.Id] = fields[q.Id].Text;
            Typed?.Invoke();
        };
        return fields[q.Id] = f;
    }

    private IEnumerable<UIElement> FromOcr()
    {
        if (read is null || this[TypeQaArgs.TextId] != read) yield break;
        var note = StudioProps.Words(Tr("OCR로 채움, 고칠 수 있음", "Filled by OCR, editable"), faint: true);
        note.Margin = new Thickness(0, 6, 0, 0);
        yield return note;
    }

    /// The version without decoration: dropped on its button or picked.
    private FrameworkElement Body(TypeQaQuestion q)
    {
        bool Take(IReadOnlyList<string> files)
        {
            if (files.FirstOrDefault(PictureFiles.IsPicture) is not { } file) return false;
            given[q.Id] = file;
            Picked?.Invoke();
            return true;
        }
        string have = this[q.Id];
        var key = StudioLook.Button(StudioLook.OpenFileGlyph, have.Length > 0 ? Path.GetFileName(have) : Tr("장식이 없는 버전 고르기", "Choose the version without decoration"), () =>
        {
            if (LabFileDialog.Open(host.Owner, q.Text, PictureFiles.Filter) is { } file) Take([file]);
        }, StudioField.Tall);
        key.ToolTip = have.Length > 0 ? have : null;
        LabDrop.Wire(key, files => files.Any(PictureFiles.IsPicture), Take);
        return key;
    }

    /// The text starts as what Windows OCR reads in the first picture, while the field is empty or still OCR's; `current`
    /// says whether the picture is still the one put in when the reading is done.
    public async void ReadText(string file, Func<bool> current)
    {
        bool Untouched() => this[TypeQaArgs.TextId] is var now && (now.Length == 0 || now == read);
        if (!Untouched()) return;
        if (await TypeQaOcr.Read(file) is not { } lines || !current() || !Untouched()) return;
        read = given[TypeQaArgs.TextId] = lines;
        if (fields.TryGetValue(TypeQaArgs.TextId, out var f)) f.Show(lines);
        Picked?.Invoke();
    }
}
