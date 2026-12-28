namespace Bloom.Ui;

/// A style's corner radii by what a place is, in dip; Radii hands them out.
/// `Window`: a window on glass; `Small`: a small one, of a tool or of the system. `Panel`: a card that stands for a window (a
/// notice, an alarm, a dialog over a page).
/// `Card`: a card of a page, a plate of the home; `Outer`: its corner where that lies in a corner of the window.
/// `Raised`: what lies on a card (a card in it, a picture, a well of several lines). `Tile`: a control as large as a card (a
/// switch of 시스템 with its name, a line of the system window), round at its ends where that is half its height.
/// `Block`: a card in the middle of a wide page, which nothing beside it lines up with (a turn's files, what is asked).
/// `Field`: where a conversation is typed. `Menu`: a menu, a popup list, a bar of tools.
/// `Row`: the plane of a row, an app or a day that is chosen or under the pointer. `Key`: a key cap.
/// `Press`: what is pressed or typed into, as a part of its height (half: round ends).
/// `Seat`: the plane a glyph or a mark sits on, as a part of its side (half: a circle). `App`: the same of an app's icon, and
/// of whatever stands in one list with them.
internal sealed record StyleCorners(double Window, double Small, double Panel, double Card, double Outer, double Raised, double Tile, double Block, double Field, double Menu, double Row, double Key, double Press, double Seat, double App);
