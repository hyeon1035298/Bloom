using System.Text;

namespace Bloom.Ai;

/// The end of a CLI's stderr, line by line as it comes: only the last `capacity` characters are kept, since the error a
/// CLI ends on comes after any amount of progress lines and warnings. Safe to use from any thread.
internal sealed class StderrTail
{
    /// What a chat session keeps of its CLI's stderr.
    public const int DefaultCapacity = 4000;

    private readonly StringBuilder text = new();
    private readonly int capacity;

    public StderrTail(int capacity = DefaultCapacity) => this.capacity = capacity;

    public void Append(string line)
    {
        lock (text)
        {
            text.AppendLine(line);
            if (text.Length > capacity) text.Remove(0, text.Length - capacity);
        }
    }

    public string Text()
    {
        lock (text) return text.ToString();
    }
}
