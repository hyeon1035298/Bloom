using System;
using System.Collections.Generic;
using System.IO;

namespace Bloom.Ai;

/// A picture as the APIs take it: its media type and its bytes in base64.
internal sealed record ApiImage(string MediaType, string Data)
{
    public string DataUrl => $"data:{MediaType};base64,{Data}";

    /// The pictures among `paths` that are still there (a chat's old Lens picture may be gone), read now, or taken from
    /// `read` (ApiRequest.Pictures) when read for it before.
    public static List<ApiImage> Load(IEnumerable<string> paths, Dictionary<string, ApiImage>? read = null)
    {
        var list = new List<ApiImage>();
        foreach (string p in paths)
        {
            if (read?.GetValueOrDefault(p) is not { } image)
            {
                if (!File.Exists(p) || Chats.ImageType(p) is not { } type) continue;
                image = new ApiImage(type, Convert.ToBase64String(File.ReadAllBytes(p)));
                if (read is not null) read[p] = image;
            }
            list.Add(image);
        }
        return list;
    }
}
