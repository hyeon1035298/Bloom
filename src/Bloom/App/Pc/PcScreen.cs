namespace Bloom.App;

/// A monitor whose brightness can be set, from 0 to 100. `Name`: "" where it does not say, as a built-in one mostly.
internal sealed record PcScreen(string Id, string Name, bool BuiltIn, bool Primary, double Percent);
