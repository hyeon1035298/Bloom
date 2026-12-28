namespace Bloom.App;

/// Something of the PC that it may not have: `IsRead` tells one not read yet from one that is not there.
internal readonly record struct PcValue<T>(T? Value)
{
    public bool IsRead { get; } = true;
    public bool IsMissing => IsRead && Value is null;
}
