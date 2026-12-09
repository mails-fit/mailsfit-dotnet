// Shims so the same source compiles for net8.0 and netstandard2.0.
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace MailsFit
{
    internal static class HttpContentCompat
    {
        // netstandard2.0 has no cancellable reads; the transport's per-request timeout still bounds the buffered ones.
        internal static Task<byte[]> ReadBytesAsync(this HttpContent content, CancellationToken ct) =>
#if NET5_0_OR_GREATER
            content.ReadAsByteArrayAsync(ct);
#else
            content.ReadAsByteArrayAsync();
#endif

        internal static Task<string> ReadTextAsync(this HttpContent content, CancellationToken ct) =>
#if NET5_0_OR_GREATER
            content.ReadAsStringAsync(ct);
#else
            content.ReadAsStringAsync();
#endif

        internal static Task<Stream> ReadStreamAsync(this HttpContent content, CancellationToken ct) =>
#if NET5_0_OR_GREATER
            content.ReadAsStreamAsync(ct);
#else
            content.ReadAsStreamAsync();
#endif
    }
}

#if !NET5_0_OR_GREATER
namespace System.Runtime.CompilerServices
{
    /// <summary>Lets records compile on netstandard2.0.</summary>
    internal static class IsExternalInit
    {
    }
}
#endif
