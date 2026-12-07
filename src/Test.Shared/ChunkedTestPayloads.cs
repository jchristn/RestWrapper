namespace Test.Shared
{
    using System;
    using System.Text;

    /// <summary>
    /// Response bodies served with HTTP 'Transfer-Encoding: chunked' by the test servers, and the values tests expect back.
    /// </summary>
    public static class ChunkedTestPayloads
    {
        /// <summary>
        /// An S3 ListBucketResult document containing no line breaks (the shape reported in GitHub issue #15).
        /// </summary>
        public const string Xml =
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
            "<ListBucketResult xmlns=\"http://s3.amazonaws.com/doc/2006-03-01/\">" +
            "<Name>test</Name><Prefix></Prefix><KeyCount>2</KeyCount><MaxKeys>1000</MaxKeys><IsTruncated>false</IsTruncated>" +
            "<Contents><Key>a.txt</Key><Size>5</Size></Contents>" +
            "<Contents><Key>b.txt</Key><Size>7</Size></Contents>" +
            "</ListBucketResult>";

        /// <summary>
        /// A pretty-printed XML document whose line breaks must survive intact.
        /// </summary>
        public const string XmlPretty =
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n" +
            "<ListAllMyBucketsResult>\r\n" +
            "  <Buckets>\r\n" +
            "    <Bucket><Name>alpha</Name></Bucket>\r\n" +
            "    <Bucket><Name>beta</Name></Bucket>\r\n" +
            "  </Buckets>\r\n" +
            "</ListAllMyBucketsResult>\r\n";

        /// <summary>
        /// An S3 error document, served with a 404 status.
        /// </summary>
        public const string ErrorXml =
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
            "<Error><Code>NoSuchBucket</Code><Message>The specified bucket does not exist</Message><BucketName>missing</BucketName></Error>";

        /// <summary>
        /// A JSON document matching SamplePayload.
        /// </summary>
        public const string Json = "{\"Name\":\"chunked-json\",\"Value\":42}";

        /// <summary>
        /// Text with LF, CRLF, an empty line, and no trailing line break; must be returned verbatim.
        /// </summary>
        public const string Multiline = "line one\nline two\r\nline three\n\nline five";

        /// <summary>
        /// Text containing multi-byte UTF-8 characters.
        /// </summary>
        public const string Utf8 = "héllo wörld — 日本語 \U0001F680 done";

        /// <summary>
        /// 1,024 bytes covering every byte value four times, including 0x00, '\r' and '\n'.
        /// </summary>
        public static byte[] Binary
        {
            get
            {
                byte[] ret = new byte[1024];
                for (int i = 0; i < ret.Length; i++) ret[i] = (byte)(i % 256);
                return ret;
            }
        }

        /// <summary>
        /// A 1 MiB deterministic payload.
        /// </summary>
        public static byte[] Large
        {
            get
            {
                byte[] ret = new byte[1024 * 1024];
                for (int i = 0; i < ret.Length; i++) ret[i] = (byte)((i * 31 + 7) & 0xFF);
                return ret;
            }
        }

        /// <summary>
        /// The body sent by the '/chunked' route: five newline-terminated lines.
        /// </summary>
        public static string LineChunks
        {
            get
            {
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < 5; i++) sb.Append("Server chunk ").Append(i.ToString()).Append('\n');
                return sb.ToString();
            }
        }

        /// <summary>
        /// Build a complete raw HTTP/1.1 response that frames the body with 'Transfer-Encoding: chunked'.
        /// </summary>
        /// <param name="statusLine">Status line without the trailing CRLF, e.g. 'HTTP/1.1 200 OK'.</param>
        /// <param name="contentType">Content-Type header value.</param>
        /// <param name="body">Body bytes.</param>
        /// <param name="chunkSize">Bytes per HTTP chunk; minimum 1.</param>
        /// <param name="chunkExtension">Optional chunk extension appended to each chunk size line, e.g. ';name=value'.</param>
        /// <param name="trailers">Optional trailer header lines (without CRLF) sent after the last chunk.</param>
        /// <param name="lowercaseHex">True to write chunk sizes in lowercase hexadecimal; false for uppercase.</param>
        /// <returns>Response bytes.</returns>
        public static byte[] BuildRawChunkedResponse(
            string statusLine,
            string contentType,
            byte[] body,
            int chunkSize,
            string chunkExtension = "",
            string[]? trailers = null,
            bool lowercaseHex = false)
        {
            if (chunkSize < 1) throw new ArgumentOutOfRangeException(nameof(chunkSize));

            using System.IO.MemoryStream ms = new System.IO.MemoryStream();
            WriteAscii(ms, statusLine + "\r\n");
            WriteAscii(ms, "Content-Type: " + contentType + "\r\n");
            WriteAscii(ms, "Transfer-Encoding: chunked\r\n");
            WriteAscii(ms, "Connection: close\r\n");
            WriteAscii(ms, "\r\n");

            for (int offset = 0; offset < body.Length; offset += chunkSize)
            {
                int length = Math.Min(chunkSize, body.Length - offset);
                string size = lowercaseHex ? length.ToString("x") : length.ToString("X");
                WriteAscii(ms, size + chunkExtension + "\r\n");
                ms.Write(body, offset, length);
                WriteAscii(ms, "\r\n");
            }

            WriteAscii(ms, "0" + chunkExtension + "\r\n");
            if (trailers != null)
            {
                foreach (string trailer in trailers) WriteAscii(ms, trailer + "\r\n");
            }

            WriteAscii(ms, "\r\n");
            return ms.ToArray();
        }

        /// <summary>
        /// Build a complete raw HTTP/1.1 response that sends the body with a Content-Length header (no chunking).
        /// </summary>
        /// <param name="contentType">Content-Type header value.</param>
        /// <param name="body">Body bytes.</param>
        /// <returns>Response bytes.</returns>
        public static byte[] BuildRawContentLengthResponse(string contentType, byte[] body)
        {
            using System.IO.MemoryStream ms = new System.IO.MemoryStream();
            WriteAscii(ms, "HTTP/1.1 200 OK\r\n");
            WriteAscii(ms, "Content-Type: " + contentType + "\r\n");
            WriteAscii(ms, "Content-Length: " + body.Length.ToString() + "\r\n");
            WriteAscii(ms, "Connection: close\r\n");
            WriteAscii(ms, "\r\n");
            ms.Write(body, 0, body.Length);
            return ms.ToArray();
        }

        private static void WriteAscii(System.IO.Stream stream, string value)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(value);
            stream.Write(bytes, 0, bytes.Length);
        }
    }
}
