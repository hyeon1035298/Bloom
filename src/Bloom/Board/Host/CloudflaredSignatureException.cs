using System;

namespace Bloom.Board.Host;

/// cloudflared.exe is there but does not carry Cloudflare's valid signature, so it was not run. Removing it
/// (TunnelRunner.Discard) makes the next start download Cloudflare's own file.
internal sealed class CloudflaredSignatureException(string path)
    : Exception("cloudflared.exe does not carry Cloudflare's valid signature: " + path);
