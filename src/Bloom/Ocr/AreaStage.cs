namespace Bloom.Ocr;

/// How far a pick of an area has come (PickBoard).
internal enum AreaStage
{
    /// The pointer is over a window, or over none and so over the whole monitor: a click would pick it.
    Choosing,

    /// The button is down and the pointer has not moved far enough to be a drag.
    Pressed,

    /// A free area follows the pointer.
    Dragging,

    /// An edge or a corner of the picked area follows the pointer.
    Resizing,

    /// The area is picked, and stays to be changed and drawn on.
    Settled,
}
