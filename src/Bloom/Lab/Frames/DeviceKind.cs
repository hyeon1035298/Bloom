namespace Bloom.Lab;

/// What a device frame is built like: the measured handhelds share one design, laptops, the monitor and the browser window each have their own.
internal enum DeviceKind
{
    Phone,
    Tablet,
    Watch,
    Laptop,
    Monitor,
    Browser,
}
