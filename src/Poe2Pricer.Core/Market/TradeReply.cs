using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Poe2Pricer.Core.Market;

// One bounded read for rejected searches. Successful payloads remain available to their usual consumer.
internal sealed record TradeReply(ReadOnlyMemory<byte> Bytes, bool Partial)
{
    private const int Inspect = 4096;
    private const int Limit = 1024;
    private static readonly JsonSerializerOptions Options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static async Task<TradeReply?> Read(HttpResponseMessage response, long maximum, CancellationToken token)
    {
        bool limited = response.StatusCode == HttpStatusCode.TooManyRequests;
        var content = response.Content;
        if (limited && content.Headers.ContentLength == null && response.Headers.TransferEncodingChunked != true)
            return null;
        if (response.IsSuccessStatusCode)
            await content.LoadIntoBufferAsync(maximum, token);
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(token);
        if (limited)
            timer.CancelAfter(150);
        try
        {
            var stream = await content.ReadAsStreamAsync(timer.Token).WaitAsync(timer.Token);
            if (response.IsSuccessStatusCode && !stream.CanSeek)
                return null;
            var position = stream.CanSeek ? stream.Position : 0;
            var buffer = new byte[Inspect];
            int count = await stream.ReadAtLeastAsync(buffer, Inspect, throwOnEndOfStream: false, timer.Token)
                .AsTask().WaitAsync(timer.Token);
            if (response.IsSuccessStatusCode)
                stream.Position = position;
            return new(buffer.AsMemory(0, count), count == Inspect && content.Headers.ContentLength != Inspect);
        }
        catch (Exception error) when (!response.IsSuccessStatusCode &&
            (TradeClient.IsFault(error) || error is NotSupportedException or OperationCanceledException or TimeoutException))
        {
            return null;
        }
    }

    // Only the service message may contain free text. Mask string values, unknown keys and identifiers in listing data.
    public string Detail()
    {
        if (Bytes.IsEmpty)
            return " response=<empty>";
        try
        {
            string safe = Preview();
            var bytes = Encoding.UTF8.GetBytes(safe);
            int length = Math.Min(bytes.Length, Limit);
            while (length < bytes.Length && (bytes[length] & 0xC0) == 0x80)
                length--;
            string flag = Partial || Bytes.Length > Limit || length < bytes.Length ? " truncated=true" : "";
            return flag + " response=" + Encoding.UTF8.GetString(bytes, 0, length);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException or RegexMatchTimeoutException)
        {
            return " response=<unreadable>";
        }
    }

    private string Preview()
    {
        var input = Bytes.Span;
        string raw = Encoding.UTF8.GetString(input).TrimStart();
        if (!raw.StartsWith('{') && !raw.StartsWith('['))
            return Clean(raw);
        var reader = new Utf8JsonReader(input, isFinalBlock: !Partial, state: default);
        var output = new StringBuilder();
        string key = "";
        bool error = false;
        int offset = 0;
        while (reader.Read() && output.Length < Limit)
        {
            int start = (int)reader.TokenStartIndex;
            output.Append(Encoding.UTF8.GetString(input[offset..start]).Trim());
            offset = (int)reader.BytesConsumed;
            switch (reader.TokenType)
            {
                case JsonTokenType.PropertyName:
                    key = reader.GetString()!;
                    if (reader.CurrentDepth == 1)
                        error = key == "error";
                    string name = key is "error" or "message" or "code" or "total" or "result" or "id" or "listing"
                        or "account" or "name" or "item" or "price" or "stash" or "amount" or "currency" or "type" ? key : "*";
                    output.Append('"').Append(name).Append("\":");
                    break;
                case JsonTokenType.String:
                    output.Append(error && key == "message" && reader.CurrentDepth == 2
                        ? JsonSerializer.Serialize(Clean(reader.GetString()!), Options) : "\"*\"");
                    break;
                case JsonTokenType.Number when key is not ("code" or "total" or "amount"):
                    output.Append("null");
                    break;
                default:
                    output.Append(Encoding.UTF8.GetString(input[start..offset]));
                    break;
            }
        }
        if (Partial && error && key == "message" && reader.CurrentDepth == 2 && output.Length < Limit)
        {
            var tail = Encoding.UTF8.GetString(input[offset..]).TrimStart();
            if (tail.StartsWith('"') && !tail.Contains('\\'))
                output.Append('"').Append(Clean(tail[1..]));
        }
        return output.ToString();
    }

    private static string Clean(string text)
    {
        const string pattern = @"(?i)https?://\S+|\S+@\S+|\S+#\d+|(?:authorization|cookie)\s*[:=]\s*(?:bearer\s+|basic\s+)?\S+|(?:bearer|poesessid|token|secret|password|(?:api[_-]?)?key)\b[\s:=""']+\S+|[a-z0-9._-]{32,}";
        string line = Regex.Replace(text, @"[\p{C}\p{Zl}\p{Zp}]+", " ", RegexOptions.None, TimeSpan.FromMilliseconds(100));
        return Regex.Replace(line, pattern, "[redacted]", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromMilliseconds(500));
    }
}
