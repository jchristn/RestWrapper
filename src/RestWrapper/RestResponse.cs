namespace RestWrapper
{
    using System;
    using System.Collections;
    using System.Collections.Generic;
    using System.Collections.Specialized;
    using System.IO;
    using System.Linq;
    using System.Text;
    using System.Threading.Tasks;
    using System.Text.Json;
    using System.Text.Json.Serialization;
    using Timestamps;
    using System.Net.Http;
    using System.Threading;

    /// <summary>
    /// RESTful response from the server.
    /// Encapsulate this object in a using block.
    /// </summary>
    public class RestResponse : IDisposable
    {
        #region Public-Members

        /// <summary>
        /// Information related to the start, end, and total time for the operation.
        /// </summary>
        public Timestamp Time { get; internal set; } = new Timestamp();

        /// <summary>
        /// The protocol and version.
        /// </summary>
        public string ProtocolVersion { get; internal set; } = null;

        /// <summary>
        /// Response headers.  A header received more than once (for example, Set-Cookie) is stored as one entry per value:
        /// use Headers.GetValues(name) to read the individual values, while Headers[name] returns them comma-joined.
        /// </summary>
        public NameValueCollection Headers
        {
            get
            {
                return _Headers;
            }
            set
            {
                if (value == null) _Headers = new NameValueCollection(StringComparer.InvariantCultureIgnoreCase);
                else _Headers = value;
            }
        }

        /// <summary>
        /// The content encoding returned from the server.
        /// </summary>
        public string ContentEncoding { get; internal set; } = null;

        /// <summary>
        /// The content type returned from the server.
        /// </summary>
        public string ContentType { get; internal set; } = null;

        /// <summary>
        /// The character set used in the encoding.
        /// </summary>
        public string CharacterSet { get; internal set; } = null;

        /// <summary>
        /// The number of bytes contained in the response body byte array.
        /// </summary>
        public long? ContentLength { get; internal set; } = null;

        /// <summary>
        /// Boolean indicating if the response was sent with HTTP 'Transfer-Encoding: chunked'.
        /// Default is false; set automatically from the response headers.
        /// This flag is informational: the HTTP chunk framing is removed by HttpClient before the body is exposed,
        /// so the body can be read in full with Data, DataAsBytes, DataAsString, or DataFromJson.
        /// When true, ReadChunkAsync() may be used instead to read the body as a sequence of newline-delimited chunks.
        /// A response body can be consumed only one way: once ReadChunkAsync() has been called, the Data accessors throw,
        /// and once a Data accessor has been used, ReadChunkAsync() throws.
        /// HTTP/2 and HTTP/3 responses never carry this header, so this value is false for them.
        /// </summary>
        public bool ChunkedTransferEncoding { get; set; } = false;

        /// <summary>
        /// Boolean indicating if server-sent events are being used.
        /// </summary>
        public bool ServerSentEvents { get; set; } = false;

        /// <summary>
        /// The HTTP status code returned with the response.
        /// </summary>
        public int StatusCode { get; internal set; } = 0;

        /// <summary>
        /// Boolean indicating if the status code indicates success.
        /// </summary>
        public bool IsSuccessStatusCode
        {
            get => (StatusCode >= 200 && StatusCode <= 299);
        }

        /// <summary>
        /// The HTTP status description associated with the HTTP status code.
        /// </summary>
        public string StatusDescription { get; internal set; } = null;

        /// <summary>
        /// The stream containing the response data returned from the server.
        /// Null for HEAD responses and responses without content.
        /// Available for responses sent with 'Transfer-Encoding: chunked'; the stream contains the complete body with the HTTP chunk framing already removed.
        /// Accessing this property means the body is being consumed through the Data accessors, after which ReadChunkAsync() cannot be used.
        /// This property is not thread-safe.
        /// </summary>
        /// <exception cref="InvalidOperationException">Thrown when the response uses server-sent events, or when ReadChunkAsync() has already been used to read the body.</exception>
        [JsonIgnore]
        public Stream Data
        {
            get
            {
                if (ServerSentEvents) throw new InvalidOperationException("The REST response is configured with server-sent events.  Use ReadEventAsync() instead.");
                if (_ChunkedReadStarted) throw new InvalidOperationException("The REST response body is already being read with ReadChunkAsync().  Continue using ReadChunkAsync() to read the remaining data.");
                _BodyAccessed = true;
                return _Data;
            }
            internal set
            {
                _Data = value;
            }
        }

        /// <summary>
        /// Read the data stream fully into a byte array.
        /// If you use this property, the 'Data' property will be fully read.
        /// The result is cached, so repeated reads return the same bytes.
        /// Null for HEAD responses and responses without content.
        /// Works for responses sent with 'Transfer-Encoding: chunked', returning the complete body without HTTP chunk framing.
        /// This property is not thread-safe.
        /// </summary>
        /// <exception cref="InvalidOperationException">Thrown when the response uses server-sent events, or when ReadChunkAsync() has already been used to read the body.</exception>
        [JsonIgnore]
        public byte[] DataAsBytes
        {
            get
            {
                if (ServerSentEvents) throw new InvalidOperationException("The REST response is configured with server-sent events.  Use ReadEventAsync() instead.");
                if (_ChunkedReadStarted) throw new InvalidOperationException("The REST response body is already being read with ReadChunkAsync().  Continue using ReadChunkAsync() to read the remaining data.");
                if (_DataAsBytes == null && Data != null && Data.CanRead)
                    _DataAsBytes = StreamToBytes(Data);
                return _DataAsBytes;
            }
        }

        /// <summary>
        /// Read the data stream fully into a UTF-8 string.
        /// If you use this property, the 'Data' property will be fully read.
        /// The underlying bytes are cached, so repeated reads return the same value.
        /// Null for HEAD responses and responses without content.
        /// Works for responses sent with 'Transfer-Encoding: chunked', returning the complete body without HTTP chunk framing.
        /// This property is not thread-safe.
        /// </summary>
        /// <exception cref="InvalidOperationException">Thrown when the response uses server-sent events, or when ReadChunkAsync() has already been used to read the body.</exception>
        [JsonIgnore]
        public string DataAsString
        {
            get
            {
                if (ServerSentEvents) throw new InvalidOperationException("The REST response is configured with server-sent events.  Use ReadEventAsync() instead.");
                if (_ChunkedReadStarted) throw new InvalidOperationException("The REST response body is already being read with ReadChunkAsync().  Continue using ReadChunkAsync() to read the remaining data.");
                if (_DataAsBytes != null) return Encoding.UTF8.GetString(_DataAsBytes);
                if (Data == null) return null;
                if (Data.CanRead)
                {
                    _DataAsBytes = StreamToBytes(Data);
                    return Encoding.UTF8.GetString(_DataAsBytes);
                }
                return null;
            }
        }

        /// <summary>
        /// JSON serialization helper.
        /// </summary>
        [JsonIgnore]
        public ISerializationHelper SerializationHelper
        {
            get
            {
                return _Serializer;
            }
            set
            {
                if (value == null) throw new ArgumentNullException(nameof(SerializationHelper));
                _Serializer = value;
            }
        }

        #endregion

        #region Private-Members

        private HttpResponseMessage _Response = null;
        private Stream _Data = null;
        private byte[] _DataAsBytes = null;
        private ISerializationHelper _Serializer = new DefaultSerializationHelper();
        private NameValueCollection _Headers = new NameValueCollection(StringComparer.InvariantCultureIgnoreCase);
        private bool _DisposedValue = false;

        private ServerSentEventReader _ServerSentEventReader = null;

        private Stream _ChunkedDataStream = null;
        private byte[] _ChunkedByteBuffer = new byte[1];
        private int? _ChunkedPendingByte = null;
        private bool _ChunkedReadStarted = false;
        private bool _BodyAccessed = false;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// RESTful response from the server.
        /// Encapsulate this object in a using block.
        /// </summary>
        public RestResponse()
        {

        }

        /// <summary>
        /// An organized object containing frequently used response parameters from a RESTful HTTP request.
        /// </summary>
        /// <param name="resp">HTTP response message.</param>
        public RestResponse(HttpResponseMessage resp)
        {
            _Response = resp ?? throw new ArgumentNullException(nameof(resp));

            ProtocolVersion = "HTTP/" + _Response.Version.ToString();
            StatusCode = (int)_Response.StatusCode;
            StatusDescription = _Response.StatusCode.ToString();

            ChunkedTransferEncoding = _Response.Headers.TransferEncoding?.Any(x => x.Value.Equals("chunked", StringComparison.OrdinalIgnoreCase)) ?? false;
            ServerSentEvents = _Response.Content.Headers.ContentType?.MediaType == "text/event-stream";

            if (_Response.Content != null && _Response.Content.Headers != null)
            {
                ContentType = _Response.Content.Headers.ContentType?.MediaType ?? "application/octet-stream";
                CharacterSet = _Response.Content.Headers.ContentType?.CharSet ?? "utf-8";

                if (_Response.Content.Headers.ContentLength != null)
                    ContentLength = _Response.Content.Headers.ContentLength;

                if (_Response.Content.Headers.ContentEncoding != null)
                    ContentEncoding = string.Join(",", _Response.Content.Headers.ContentEncoding);
            }

            // Add each value separately so Headers.GetValues(key) returns the individual values
            // (for example, one entry per Set-Cookie). Headers[key] still returns them comma-joined.
            foreach (KeyValuePair<string, IEnumerable<string>> header in _Response.Headers)
            {
                string key = header.Key;
                foreach (string val in header.Value)
                {
                    Headers.Add(key, val);
                }
            }

            if (_Response.Content != null && _Response.RequestMessage.Method != HttpMethod.Head)
            {
                _Data = _Response.Content.ReadAsStreamAsync().ConfigureAwait(false).GetAwaiter().GetResult();
                if (ServerSentEvents) _ServerSentEventReader = new ServerSentEventReader(_Data);
            }
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Dispose.
        /// </summary>
        /// <param name="disposing">Disposing.</param>
        protected virtual void Dispose(bool disposing)
        {
            if (!_DisposedValue)
            {
                if (disposing)
                {
                }

                Time = null;
                ProtocolVersion = null;
                ContentEncoding = null;
                ContentType = null;
                StatusDescription = null;
                Data = null;
                
                _Headers = null;
                _Serializer = null;
                _DataAsBytes = null;

                _Response?.Dispose();
                _ServerSentEventReader?.Dispose();
                _ChunkedDataStream?.Dispose();

                _DisposedValue = true;
            }
        }

        /// <summary>
        /// Dispose.
        /// </summary>
        public void Dispose()
        {
            // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
            Dispose(disposing: true);
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// Creates a human-readable string of the object.
        /// </summary>
        /// <returns>String.</returns>
        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.AppendLine("REST Response");

            if (Headers != null && Headers.Count > 0)
            {
                sb.AppendLine("  Headers");
                for (int i = 0; i < Headers.Count; i++)
                {
                    sb.Append("  | ")
                      .Append(Headers.GetKey(i))
                      .Append(": ")
                      .Append(Headers.Get(i))
                      .AppendLine();
                }
            }

            if (!String.IsNullOrEmpty(ContentEncoding))
                sb.Append("  Content Encoding   : ").AppendLine(ContentEncoding);

            if (!String.IsNullOrEmpty(ContentType))
                sb.Append("  Content Type       : ").AppendLine(ContentType);

            sb.Append("  Status Code        : ").AppendLine(StatusCode.ToString())
              .Append("  Status Description : ").AppendLine(StatusDescription)
              .Append("  Content Length     : ").AppendLine(ContentLength.ToString())
              .Append("  Chunked Transfer   : ").AppendLine(ChunkedTransferEncoding.ToString())
              .Append("  Server-Sent Events : ").AppendLine(ServerSentEvents.ToString())
              .AppendLine("  Time")
              .Append("  | Start (UTC)      : ").AppendLine(Time.Start.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss"));

            if (Time.End != null)
            {
                sb.Append("  | End (UTC)        : ").AppendLine(Time.End.Value.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss"))
                  .Append("  | Total            : ").Append(Time.TotalMs).AppendLine("ms");
            }

            sb.Append("  Data               : ");
            if (ChunkedTransferEncoding) sb.Append("[chunked]");
            else if (ServerSentEvents) sb.Append("[server-sent events]");
            else if (_Data != null && ContentLength > 0) sb.Append("[stream]");
            else sb.Append("[none]");
            sb.AppendLine();

            return sb.ToString();
        }

        /// <summary>
        /// Deserialize JSON data to an object type of your choosing.
        /// Works for responses sent with 'Transfer-Encoding: chunked'.
        /// This method is not thread-safe.
        /// </summary>
        /// <typeparam name="T">Type.</typeparam>
        /// <returns>Instance.</returns>
        /// <exception cref="InvalidOperationException">Thrown when the response uses server-sent events, when ReadChunkAsync() has already been used to read the body, or when the response has no data.</exception>
        public T DataFromJson<T>()where T : class, new()
        {
            if (ServerSentEvents) throw new InvalidOperationException("The REST response is configured with server-sent events.  Use ReadEventAsync() instead.");
            if (_ChunkedReadStarted) throw new InvalidOperationException("The REST response body is already being read with ReadChunkAsync().  Continue using ReadChunkAsync() to read the remaining data.");
            if (String.IsNullOrEmpty(DataAsString)) throw new InvalidOperationException("No data in the REST response.");
            return _Serializer.DeserializeJson<T>(DataAsString);
        }

        /// <summary>
        /// Read the next server-sent event.  Only appropriate for responses where ServerSentEvents is true.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>Server-sent event.</returns>
        public async Task<ServerSentEvent> ReadEventAsync(CancellationToken token = default)
        {
            if (!ServerSentEvents) throw new InvalidOperationException("The REST response is not configured with server-sent events.");
            return await _ServerSentEventReader.ReadNextEventAsync(token).ConfigureAwait(false);
        }

        /// <summary>
        /// Read the next newline-delimited chunk of the response body.  Only appropriate for responses where ChunkedTransferEncoding is true.
        /// Each chunk is the data up to the next line feed; carriage returns are removed.  This splits the body on line boundaries
        /// and does not correspond to the HTTP chunk framing, so to read an ordinary document use DataAsString, DataAsBytes, Data, or DataFromJson instead.
        /// Once this method has been called, the Data accessors throw.
        /// This method is not thread-safe.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>Chunk data, or null if called after the final chunk.</returns>
        /// <exception cref="InvalidOperationException">Thrown when ChunkedTransferEncoding is false, or when the body has already been accessed through Data, DataAsBytes, DataAsString, or DataFromJson.</exception>
        /// <exception cref="OperationCanceledException">Thrown when the token is canceled.</exception>
        public async Task<ChunkData> ReadChunkAsync(CancellationToken token = default)
        {
            if (!ChunkedTransferEncoding) throw new InvalidOperationException("The REST response is not configured with chunked transfer encoding.");
            if (_BodyAccessed) throw new InvalidOperationException("The REST response body has already been accessed through Data, DataAsBytes, DataAsString, or DataFromJson.  ReadChunkAsync() cannot be used after the body has been accessed.");
            token.ThrowIfCancellationRequested();

            _ChunkedReadStarted = true;

            if (_ChunkedDataStream == null)
            {
                if (_Data == null) return null;
                _ChunkedDataStream = _Data;
            }

            using (MemoryStream chunkStream = new MemoryStream())
            {
                bool dataReceived = false;

                while (true)
                {
                    int nextByte = await ReadNextChunkByteAsync(token).ConfigureAwait(false);
                    if (nextByte == -1)
                    {
                        if (!dataReceived) return null;
                        break;
                    }

                    dataReceived = true;

                    if (nextByte == '\n') break;
                    if (nextByte == '\r') continue;

                    chunkStream.WriteByte((byte)nextByte);
                }

                bool isFinal = await PeekChunkEndOfStreamAsync(token).ConfigureAwait(false);

                return new ChunkData
                {
                    Data = chunkStream.ToArray(),
                    IsFinal = isFinal
                };
            }
        }

        #endregion
         
        #region Private-Methods

        private byte[] StreamToBytes(Stream input)
        {  
            byte[] buffer = new byte[16 * 1024];
            using (MemoryStream ms = new MemoryStream())
            {
                int read;

                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    ms.Write(buffer, 0, read);
                }

                byte[] ret = ms.ToArray();
                return ret;
            }
        }

        private async Task<int> ReadNextChunkByteAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();

            if (_ChunkedPendingByte != null)
            {
                int pending = _ChunkedPendingByte.Value;
                _ChunkedPendingByte = null;
                return pending;
            }

            int read = await _ChunkedDataStream.ReadAsync(_ChunkedByteBuffer, 0, 1, token).ConfigureAwait(false);
            if (read == 0) return -1;
            return _ChunkedByteBuffer[0];
        }

        private async Task<bool> PeekChunkEndOfStreamAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();

            if (_ChunkedPendingByte != null) return false;

            int read = await _ChunkedDataStream.ReadAsync(_ChunkedByteBuffer, 0, 1, token).ConfigureAwait(false);
            if (read == 0) return true;

            _ChunkedPendingByte = _ChunkedByteBuffer[0];
            return false;
        }

        #endregion
    }
}
