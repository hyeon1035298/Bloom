namespace Bloom.Ocr.GoogleLens;

/// The request Chrome's Lens overlay sends for a whole picture with translation on (LensOverlayServerRequest with an
/// objects_request), as Chromium builds it in LensOverlayQueryController: field numbers from Chromium's
/// third_party/lens_server_proto (BSD), the choice of fields from chrome-lens-py (MIT) create_ocr_translate_request.
internal static class LensRequest
{
    private const int PlatformWeb = 3, SurfaceChromium = 4, RenderingLensOverlay = 14, FilterTranslate = 2;

    /// The region and time zone every request states (Chrome's own; the reading does not depend on them).
    public const string Region = "US", TimeZone = "America/New_York";

    /// The source language Lens detects itself: the field's default, so left out as Chrome leaves it out.
    public const string AutoSource = "auto";

    /// `jpeg` the picture, `width` × `height` its size; `reading` the language to read in ("" = Lens's own detection),
    /// `source` the language to translate from ("auto" = detected), `target` the one to translate into.
    public static byte[] Make(byte[] jpeg, int width, int height, string reading, string source, string target, ulong uuid, ulong timeUsec) =>
        new ProtoWriter().Message(1, objects => objects // objects_request
            .Message(1, context => context // request_context
                .Message(3, id => id // request_id
                    .UInt(1, uuid)
                    .UInt(2, 1) // sequence_id
                    .UInt(3, 1) // image_sequence_id
                    .UInt(7, timeUsec))
                .Message(4, client => client // client_context
                    .UInt(1, PlatformWeb)
                    .UInt(2, SurfaceChromium)
                    .Message(4, locale => locale.Text(1, reading).Text(2, Region).Text(3, TimeZone))
                    .Message(17, filters => filters.Message(1, filter => filter // client_filters.filter
                        .UInt(1, FilterTranslate)
                        .Message(3, translate => translate.Text(1, target).Text(2, source == AutoSource ? "" : source))))
                    .Message(20, rendering => rendering.UInt(2, RenderingLensOverlay))))
            .Message(3, image => image // image_data
                .Message(1, payload => payload.Bytes(1, jpeg))
                .Message(3, meta => meta.Int(1, width).Int(2, height))))
        .ToArray();
}
