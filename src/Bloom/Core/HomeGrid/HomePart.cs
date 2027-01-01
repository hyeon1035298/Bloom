using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace Bloom.Core;

/// A part of the home while it is edited: a block, parts under one another, or parts side by side, each made of the same again.
/// It says how high every block was made, and not where it is drawn: HomePlanLayout works that out, and nothing keeps it here.
/// Widths are in tracks and heights in dip, the gap after a block included, as in HomeBox. Never changed itself.
internal abstract record HomePart
{
    /// The name of the plate its blocks were put on together by hand; it is on their pile or row.
    public string? Group { get; init; }

    /// `High`: the height it was given. The last one of a column can be drawn higher. `Own`: a hand gave it that height. The
    /// blocks of a stack are one, by the name their place has on the page.
    public sealed record Block(string Key, double High, bool Own) : HomePart
    {
        /// Its size before it was put in a wider place, for when it comes back to a narrow one.
        public HomeSize? Before { get; init; }

        /// The height it had before a hand gave it one. Any way back to that is automatic again.
        public double? Automatic { get; init; }

        /// The height it has open, for one that shows only its heading.
        public double? Open { get; init; }

        /// The height it was given, whether all of it shows now or not.
        public double Given => Own ? High : Open ?? High;

        // An outer strip saved by an older editor belongs to the block until it is sized.
        public double LeftStrip { get; init; }
        public double RightStrip { get; init; }
    }

    public abstract record Line(ImmutableArray<HomePart> Parts) : HomePart;

    /// One under another, all as wide as each other.
    public sealed record Pile(ImmutableArray<HomePart> Parts) : Line(Parts);

    /// Side by side, all as high as each other; `Tracks`: how wide each is.
    public sealed record Row(ImmutableArray<HomePart> Parts, ImmutableArray<double> Tracks) : Line(Parts);

    /// The blocks in it, from the top and from the left.
    public IEnumerable<Block> Blocks => this is Line line ? line.Parts.SelectMany(p => p.Blocks) : [(Block)this];

    public IEnumerable<string> Keys => Blocks.Select(b => b.Key);

    public Block? Find(string key) => Blocks.FirstOrDefault(b => b.Key == key);

    /// Whether it is just the blocks `keys`.
    public bool Is(IReadOnlyCollection<string> keys) => Blocks.Count() == keys.Count && Keys.All(keys.Contains);
}
