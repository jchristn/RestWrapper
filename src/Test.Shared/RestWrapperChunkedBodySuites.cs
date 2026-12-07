namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Net;
    using System.Net.Http;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;

    using RestWrapper;

    using Touchstone.Core;

    /// <summary>
    /// Suites covering responses sent with HTTP 'Transfer-Encoding: chunked' (GitHub issue #15).
    /// HTTP chunk framing is transport-level and removed by HttpClient, so the full body must be readable through
    /// Data, DataAsBytes, DataAsString and DataFromJson.  ReadChunkAsync remains available, and a body can be consumed
    /// only one way: through the Data accessors or through ReadChunkAsync, never both.
    /// </summary>
    public static partial class RestWrapperSuites
    {
        private const string ChunkReadInProgressMessage = "ReadChunkAsync()";
        private const string BodyAlreadyAccessedMessage = "already been accessed";

        private static TestSuiteDescriptor ChunkedBodyDirectSuite()
        {
            string suiteId = "ChunkedBody.Direct";

            return new TestSuiteDescriptor(
                suiteId: suiteId,
                displayName: "Chunked-encoded response bodies, synthetic responses",
                cases: new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(suiteId, "FlagIsSetFromHeader", "ChunkedTransferEncoding is still set from the Transfer-Encoding header", ct => TestChunkedDirectFlagIsSetFromHeaderAsync()),
                    new TestCaseDescriptor(suiteId, "DataAsStringReturnsXml", "DataAsString returns a chunked XML document in full", ct => TestChunkedDirectDataAsStringReturnsXmlAsync()),
                    new TestCaseDescriptor(suiteId, "DataAsStringKeepsLineBreaks", "DataAsString returns line breaks verbatim instead of splitting on them", ct => TestChunkedDirectDataAsStringKeepsLineBreaksAsync()),
                    new TestCaseDescriptor(suiteId, "DataAsBytesExact", "DataAsBytes returns binary bodies byte-for-byte, including CR and LF bytes", ct => TestChunkedDirectDataAsBytesExactAsync()),
                    new TestCaseDescriptor(suiteId, "DataStreamReadable", "The Data stream can be read directly", ct => TestChunkedDirectDataStreamReadableAsync()),
                    new TestCaseDescriptor(suiteId, "DataFromJsonWorks", "DataFromJson deserializes a chunked JSON body", ct => TestChunkedDirectDataFromJsonWorksAsync()),
                    new TestCaseDescriptor(suiteId, "DataAsStringRepeatable", "Repeated DataAsString reads return the same value", ct => TestChunkedDirectDataAsStringRepeatableAsync()),
                    new TestCaseDescriptor(suiteId, "StringThenBytesConsistent", "DataAsString followed by DataAsBytes and DataFromJson return consistent data", ct => TestChunkedDirectStringThenBytesConsistentAsync()),
                    new TestCaseDescriptor(suiteId, "BytesThenStringConsistent", "DataAsBytes followed by DataAsString returns consistent data", ct => TestChunkedDirectBytesThenStringConsistentAsync()),
                    new TestCaseDescriptor(suiteId, "Utf8Preserved", "Multi-byte UTF-8 text is decoded correctly", ct => TestChunkedDirectUtf8PreservedAsync()),
                    new TestCaseDescriptor(suiteId, "EmptyBody", "An empty chunked body reads as empty, and DataFromJson reports no data", ct => TestChunkedDirectEmptyBodyAsync()),
                    new TestCaseDescriptor(suiteId, "ErrorStatusBodyReadable", "A chunked error body on a non-success status is readable", ct => TestChunkedDirectErrorStatusBodyReadableAsync()),
                    new TestCaseDescriptor(suiteId, "HeadHasNoBody", "HEAD responses with a chunked header expose no body and do not throw", ct => TestChunkedDirectHeadHasNoBodyAsync()),
                    new TestCaseDescriptor(suiteId, "AccessorsThrowAfterReadChunk", "All Data accessors throw once ReadChunkAsync has started", ct => TestChunkedDirectAccessorsThrowAfterReadChunkAsync()),
                    new TestCaseDescriptor(suiteId, "AccessorsThrowAfterChunksExhausted", "Data accessors still throw after ReadChunkAsync has read to the end", ct => TestChunkedDirectAccessorsThrowAfterChunksExhaustedAsync()),
                    new TestCaseDescriptor(suiteId, "ReadChunkContinuesAfterRejectedAccessor", "A rejected Data accessor does not disturb ReadChunkAsync", ct => TestChunkedDirectReadChunkContinuesAfterRejectedAccessorAsync()),
                    new TestCaseDescriptor(suiteId, "ReadChunkThrowsAfterDataAsString", "ReadChunkAsync throws after DataAsString", ct => TestChunkedDirectReadChunkThrowsAfterAsync(r => { string? x = r.DataAsString; })),
                    new TestCaseDescriptor(suiteId, "ReadChunkThrowsAfterDataAsBytes", "ReadChunkAsync throws after DataAsBytes", ct => TestChunkedDirectReadChunkThrowsAfterAsync(r => { byte[]? x = r.DataAsBytes; })),
                    new TestCaseDescriptor(suiteId, "ReadChunkThrowsAfterData", "ReadChunkAsync throws after the Data stream is accessed", ct => TestChunkedDirectReadChunkThrowsAfterAsync(r => { Stream? x = r.Data; })),
                    new TestCaseDescriptor(suiteId, "ReadChunkThrowsAfterDataFromJson", "ReadChunkAsync throws after DataFromJson", ct => TestChunkedDirectReadChunkThrowsAfterAsync(r => { SamplePayload x = r.DataFromJson<SamplePayload>(); }, ChunkedTestPayloads.Json)),
                    new TestCaseDescriptor(suiteId, "RejectedReadChunkKeepsData", "A rejected ReadChunkAsync leaves the cached body intact", ct => TestChunkedDirectRejectedReadChunkKeepsDataAsync()),
                    new TestCaseDescriptor(suiteId, "CanceledReadChunkKeepsAccessors", "A ReadChunkAsync canceled before reading does not lock out the Data accessors", ct => TestChunkedDirectCanceledReadChunkKeepsAccessorsAsync()),
                    new TestCaseDescriptor(suiteId, "SseTakesPrecedence", "Server-sent event responses with a chunked header still guard the Data accessors", ct => TestChunkedDirectSseTakesPrecedenceAsync()),
                    new TestCaseDescriptor(suiteId, "FlagFalseDisablesReadChunk", "Setting ChunkedTransferEncoding to false disables ReadChunkAsync but not the body", ct => TestChunkedDirectFlagFalseDisablesReadChunkAsync()),
                    new TestCaseDescriptor(suiteId, "FlagTrueEnablesReadChunk", "Setting ChunkedTransferEncoding to true enables ReadChunkAsync on other responses", ct => TestChunkedDirectFlagTrueEnablesReadChunkAsync()),
                    new TestCaseDescriptor(suiteId, "NonChunkedUnaffected", "Responses without a chunked header behave as before", ct => TestChunkedDirectNonChunkedUnaffectedAsync())
                });
        }

        private static TestSuiteDescriptor ChunkedBodyTransportSuite(RequestTransportMode mode)
        {
            string suiteId = "ChunkedBody." + ModeId(mode);
            string modeLabel = ModeLabel(mode);

            return new TestSuiteDescriptor(
                suiteId: suiteId,
                displayName: "Chunked-encoded response bodies over HTTP (" + modeLabel + ")",
                cases: new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(suiteId, "XmlDataAsString", "Chunked XML is returned in full by DataAsString using " + modeLabel, ct => TestChunkedLiveXmlDataAsStringAsync(mode, ct)),
                    new TestCaseDescriptor(suiteId, "PrettyXmlDataAsString", "Chunked multi-line XML keeps its line breaks using " + modeLabel, ct => TestChunkedLiveTextAsync(mode, "/chunked-xml-pretty", ChunkedTestPayloads.XmlPretty, ct)),
                    new TestCaseDescriptor(suiteId, "JsonDataFromJson", "Chunked JSON deserializes through DataFromJson using " + modeLabel, ct => TestChunkedLiveJsonDataFromJsonAsync(mode, ct)),
                    new TestCaseDescriptor(suiteId, "MultilineVerbatim", "Chunked text with mixed line breaks is returned verbatim using " + modeLabel, ct => TestChunkedLiveTextAsync(mode, "/chunked-multiline", ChunkedTestPayloads.Multiline, ct)),
                    new TestCaseDescriptor(suiteId, "Utf8SplitAcrossChunks", "UTF-8 characters split across HTTP chunks decode correctly using " + modeLabel, ct => TestChunkedLiveTextAsync(mode, "/chunked-utf8", ChunkedTestPayloads.Utf8, ct)),
                    new TestCaseDescriptor(suiteId, "BinaryDataAsBytes", "Chunked binary bodies are exact through DataAsBytes using " + modeLabel, ct => TestChunkedLiveBytesAsync(mode, "/chunked-binary", ChunkedTestPayloads.Binary, ct)),
                    new TestCaseDescriptor(suiteId, "LargeDataAsBytes", "A 1 MiB chunked body is exact through DataAsBytes using " + modeLabel, ct => TestChunkedLiveBytesAsync(mode, "/chunked-large", ChunkedTestPayloads.Large, ct)),
                    new TestCaseDescriptor(suiteId, "DataStreamReadable", "The Data stream of a chunked body is readable using " + modeLabel, ct => TestChunkedLiveDataStreamReadableAsync(mode, ct)),
                    new TestCaseDescriptor(suiteId, "StringThenBytesConsistent", "DataAsString then DataAsBytes are consistent using " + modeLabel, ct => TestChunkedLiveStringThenBytesConsistentAsync(mode, ct)),
                    new TestCaseDescriptor(suiteId, "EmptyBody", "An empty chunked body reads as empty using " + modeLabel, ct => TestChunkedLiveEmptyBodyAsync(mode, ct)),
                    new TestCaseDescriptor(suiteId, "ErrorStatusBodyReadable", "A chunked error body is readable on a 404 using " + modeLabel, ct => TestChunkedLiveErrorStatusBodyReadableAsync(mode, ct)),
                    new TestCaseDescriptor(suiteId, "LineChunksDataAsString", "A newline-delimited chunked body is readable in full with DataAsString using " + modeLabel, ct => TestChunkedLiveTextAsync(mode, "/chunked", ChunkedTestPayloads.LineChunks, ct)),
                    new TestCaseDescriptor(suiteId, "ReadChunkThenDataThrows", "Data accessors throw after ReadChunkAsync using " + modeLabel, ct => TestChunkedLiveReadChunkThenDataThrowsAsync(mode, ct)),
                    new TestCaseDescriptor(suiteId, "DataThenReadChunkThrows", "ReadChunkAsync throws after DataAsString using " + modeLabel, ct => TestChunkedLiveDataThenReadChunkThrowsAsync(mode, ct)),
                    new TestCaseDescriptor(suiteId, "ChunkedRequestThenDataAsString", "A chunked request's chunked response is readable with DataAsString using " + modeLabel, ct => TestChunkedLiveChunkedRequestThenDataAsStringAsync(mode, ct)),
                    new TestCaseDescriptor(suiteId, "NonChunkedUnaffected", "Content-Length responses are not flagged chunked using " + modeLabel, ct => TestChunkedLiveNonChunkedUnaffectedAsync(mode, ct)),
                    new TestCaseDescriptor(suiteId, "RawIssue15Reproduction", "The exact single-chunk XML response from issue #15 is readable using " + modeLabel, ct => TestChunkedRawIssueReproductionAsync(mode, ct)),
                    new TestCaseDescriptor(suiteId, "RawOneByteChunks", "A body framed one byte per chunk is readable using " + modeLabel, ct => TestChunkedRawFramingAsync(mode, 1, String.Empty, null, false, ct)),
                    new TestCaseDescriptor(suiteId, "RawLowercaseHexSizes", "Lowercase hex chunk sizes are handled using " + modeLabel, ct => TestChunkedRawFramingAsync(mode, 26, String.Empty, null, true, ct)),
                    new TestCaseDescriptor(suiteId, "RawExtensionsAndTrailers", "Chunk extensions and trailers do not leak into the body using " + modeLabel, ct => TestChunkedRawFramingAsync(mode, 13, ";name=value", new string[] { "X-Checksum: abc123" }, false, ct)),
                    new TestCaseDescriptor(suiteId, "RawJsonDataFromJson", "Raw chunked JSON deserializes through DataFromJson using " + modeLabel, ct => TestChunkedRawJsonAsync(mode, ct)),
                    new TestCaseDescriptor(suiteId, "RawContentLengthControl", "A raw Content-Length response is not flagged chunked using " + modeLabel, ct => TestChunkedRawContentLengthControlAsync(mode, ct))
                });
        }

        #region Synthetic-Response-Tests

        private static RestResponse CreateChunkedResponse(string body, string contentType = "application/xml", HttpStatusCode statusCode = HttpStatusCode.OK)
        {
            return CreateSyntheticResponse(HttpMethod.Get, statusCode, contentType, body, chunked: true);
        }

        private static RestResponse CreateChunkedResponse(byte[] body, string contentType = "application/octet-stream")
        {
            return CreateSyntheticResponse(HttpMethod.Get, HttpStatusCode.OK, contentType, null, chunked: true, stream: new MemoryStream(body));
        }

        private static Task TestChunkedDirectFlagIsSetFromHeaderAsync()
        {
            using RestResponse response = CreateChunkedResponse(ChunkedTestPayloads.Xml);

            AssertEqual(true, response.ChunkedTransferEncoding, "ChunkedTransferEncoding");
            AssertContains("Chunked Transfer   : True", response.ToString(), "ToString");
            AssertContains("[chunked]", response.ToString(), "ToString");
            return Task.CompletedTask;
        }

        private static Task TestChunkedDirectDataAsStringReturnsXmlAsync()
        {
            using RestResponse response = CreateChunkedResponse(ChunkedTestPayloads.Xml);

            AssertEqual(ChunkedTestPayloads.Xml, response.DataAsString ?? string.Empty, "DataAsString");
            return Task.CompletedTask;
        }

        private static Task TestChunkedDirectDataAsStringKeepsLineBreaksAsync()
        {
            using RestResponse response = CreateChunkedResponse(ChunkedTestPayloads.Multiline, "text/plain");

            AssertEqual(ChunkedTestPayloads.Multiline, response.DataAsString ?? string.Empty, "DataAsString");
            return Task.CompletedTask;
        }

        private static Task TestChunkedDirectDataAsBytesExactAsync()
        {
            using RestResponse response = CreateChunkedResponse(ChunkedTestPayloads.Binary);

            AssertBytesEqual(ChunkedTestPayloads.Binary, response.DataAsBytes, "DataAsBytes");
            return Task.CompletedTask;
        }

        private static async Task TestChunkedDirectDataStreamReadableAsync()
        {
            using RestResponse response = CreateChunkedResponse(ChunkedTestPayloads.Xml);

            Stream? data = response.Data;
            AssertNotNull(data, "Data");
            AssertTrue(data!.CanRead, "Expected Data to be readable");

            using MemoryStream ms = new MemoryStream();
            await data.CopyToAsync(ms).ConfigureAwait(false);
            AssertEqual(ChunkedTestPayloads.Xml, Encoding.UTF8.GetString(ms.ToArray()), "Data contents");
        }

        private static Task TestChunkedDirectDataFromJsonWorksAsync()
        {
            using RestResponse response = CreateChunkedResponse(ChunkedTestPayloads.Json, "application/json");

            SamplePayload payload = response.DataFromJson<SamplePayload>();
            AssertNotNull(payload, "payload");
            AssertEqual("chunked-json", payload.Name, "payload.Name");
            AssertEqual(42, payload.Value, "payload.Value");
            return Task.CompletedTask;
        }

        private static Task TestChunkedDirectDataAsStringRepeatableAsync()
        {
            using RestResponse response = CreateChunkedResponse(ChunkedTestPayloads.Xml);

            AssertEqual(ChunkedTestPayloads.Xml, response.DataAsString ?? string.Empty, "first DataAsString");
            AssertEqual(ChunkedTestPayloads.Xml, response.DataAsString ?? string.Empty, "second DataAsString");
            AssertEqual(ChunkedTestPayloads.Xml, response.DataAsString ?? string.Empty, "third DataAsString");
            return Task.CompletedTask;
        }

        private static Task TestChunkedDirectStringThenBytesConsistentAsync()
        {
            using RestResponse response = CreateChunkedResponse(ChunkedTestPayloads.Json, "application/json");

            AssertEqual(ChunkedTestPayloads.Json, response.DataAsString ?? string.Empty, "DataAsString");
            AssertBytesEqual(Encoding.UTF8.GetBytes(ChunkedTestPayloads.Json), response.DataAsBytes, "DataAsBytes");
            AssertEqual(42, response.DataFromJson<SamplePayload>().Value, "DataFromJson Value");
            return Task.CompletedTask;
        }

        private static Task TestChunkedDirectBytesThenStringConsistentAsync()
        {
            using RestResponse response = CreateChunkedResponse(ChunkedTestPayloads.Xml);

            AssertBytesEqual(Encoding.UTF8.GetBytes(ChunkedTestPayloads.Xml), response.DataAsBytes, "DataAsBytes");
            AssertEqual(ChunkedTestPayloads.Xml, response.DataAsString ?? string.Empty, "DataAsString");
            return Task.CompletedTask;
        }

        private static Task TestChunkedDirectUtf8PreservedAsync()
        {
            using RestResponse response = CreateChunkedResponse(ChunkedTestPayloads.Utf8, "text/plain; charset=utf-8");

            AssertEqual(ChunkedTestPayloads.Utf8, response.DataAsString ?? string.Empty, "DataAsString");
            return Task.CompletedTask;
        }

        private static Task TestChunkedDirectEmptyBodyAsync()
        {
            using RestResponse response = CreateChunkedResponse(string.Empty, "text/plain");

            AssertEqual(string.Empty, response.DataAsString ?? "<null>", "DataAsString");
            AssertEqual(0, (response.DataAsBytes ?? new byte[] { 1 }).Length, "DataAsBytes length");

            InvalidOperationException e = AssertThrows<InvalidOperationException>(() =>
            {
                SamplePayload payload = response.DataFromJson<SamplePayload>();
            });

            AssertContains("No data", e.Message, "DataFromJson exception message");
            return Task.CompletedTask;
        }

        private static Task TestChunkedDirectErrorStatusBodyReadableAsync()
        {
            using RestResponse response = CreateChunkedResponse(ChunkedTestPayloads.ErrorXml, "application/xml", HttpStatusCode.NotFound);

            AssertStatus(404, response.StatusCode);
            AssertEqual(false, response.IsSuccessStatusCode, "IsSuccessStatusCode");
            AssertEqual(ChunkedTestPayloads.ErrorXml, response.DataAsString ?? string.Empty, "DataAsString");
            return Task.CompletedTask;
        }

        private static Task TestChunkedDirectHeadHasNoBodyAsync()
        {
            using RestResponse response = CreateSyntheticResponse(HttpMethod.Head, HttpStatusCode.OK, "application/xml", ChunkedTestPayloads.Xml, chunked: true);

            AssertEqual(true, response.ChunkedTransferEncoding, "ChunkedTransferEncoding");
            AssertNull(response.Data, "Data");
            AssertNull(response.DataAsBytes, "DataAsBytes");
            AssertNull(response.DataAsString, "DataAsString");
            return Task.CompletedTask;
        }

        private static async Task TestChunkedDirectAccessorsThrowAfterReadChunkAsync()
        {
            using RestResponse response = CreateChunkedResponse("alpha\nbeta\ncharlie", "text/plain");

            ChunkData? first = await response.ReadChunkAsync().ConfigureAwait(false);
            AssertNotNull(first, "first chunk");

            AssertDataAccessorsRejected(response);
        }

        private static async Task TestChunkedDirectAccessorsThrowAfterChunksExhaustedAsync()
        {
            using RestResponse response = CreateChunkedResponse("alpha\nbeta", "text/plain");

            while (true)
            {
                ChunkData? chunk = await response.ReadChunkAsync().ConfigureAwait(false);
                if (chunk == null) break;
            }

            AssertDataAccessorsRejected(response);
        }

        private static async Task TestChunkedDirectReadChunkContinuesAfterRejectedAccessorAsync()
        {
            using RestResponse response = CreateChunkedResponse("alpha\nbeta\ncharlie", "text/plain");

            ChunkData? first = await response.ReadChunkAsync().ConfigureAwait(false);
            AssertDataAccessorsRejected(response);
            ChunkData? second = await response.ReadChunkAsync().ConfigureAwait(false);
            AssertDataAccessorsRejected(response);
            ChunkData? third = await response.ReadChunkAsync().ConfigureAwait(false);
            ChunkData? afterFinal = await response.ReadChunkAsync().ConfigureAwait(false);

            AssertEqual("alpha", Encoding.UTF8.GetString(first!.Data ?? Array.Empty<byte>()), "first data");
            AssertEqual("beta", Encoding.UTF8.GetString(second!.Data ?? Array.Empty<byte>()), "second data");
            AssertEqual("charlie", Encoding.UTF8.GetString(third!.Data ?? Array.Empty<byte>()), "third data");
            AssertEqual(true, third.IsFinal, "third.IsFinal");
            AssertNull(afterFinal, "after final chunk");
        }

        private static async Task TestChunkedDirectReadChunkThrowsAfterAsync(Action<RestResponse> consumeBody, string? body = null)
        {
            using RestResponse response = CreateChunkedResponse(body ?? "alpha\nbeta", "text/plain");

            consumeBody(response);

            InvalidOperationException e = await AssertThrowsAsync<InvalidOperationException>(async () =>
            {
                ChunkData? chunk = await response.ReadChunkAsync().ConfigureAwait(false);
            }).ConfigureAwait(false);

            AssertContains(BodyAlreadyAccessedMessage, e.Message, "ReadChunkAsync exception message");
        }

        private static async Task TestChunkedDirectRejectedReadChunkKeepsDataAsync()
        {
            using RestResponse response = CreateChunkedResponse("alpha\nbeta", "text/plain");

            AssertEqual("alpha\nbeta", response.DataAsString ?? string.Empty, "DataAsString before");

            await AssertThrowsAsync<InvalidOperationException>(async () =>
            {
                ChunkData? chunk = await response.ReadChunkAsync().ConfigureAwait(false);
            }).ConfigureAwait(false);

            AssertEqual("alpha\nbeta", response.DataAsString ?? string.Empty, "DataAsString after");
            AssertBytesEqual(Encoding.UTF8.GetBytes("alpha\nbeta"), response.DataAsBytes, "DataAsBytes after");
        }

        private static async Task TestChunkedDirectCanceledReadChunkKeepsAccessorsAsync()
        {
            using RestResponse response = CreateChunkedResponse(ChunkedTestPayloads.Xml);
            using CancellationTokenSource cts = new CancellationTokenSource();
            cts.Cancel();

            await AssertThrowsAsync<OperationCanceledException>(async () =>
            {
                ChunkData? chunk = await response.ReadChunkAsync(cts.Token).ConfigureAwait(false);
            }).ConfigureAwait(false);

            AssertEqual(ChunkedTestPayloads.Xml, response.DataAsString ?? string.Empty, "DataAsString");
        }

        private static async Task TestChunkedDirectSseTakesPrecedenceAsync()
        {
            using RestResponse response = CreateSyntheticResponse(HttpMethod.Get, HttpStatusCode.OK, "text/event-stream", "data: hello\n\n", chunked: true);

            AssertEqual(true, response.ChunkedTransferEncoding, "ChunkedTransferEncoding");
            AssertEqual(true, response.ServerSentEvents, "ServerSentEvents");

            InvalidOperationException e = AssertThrows<InvalidOperationException>(() =>
            {
                string? data = response.DataAsString;
            });
            AssertContains("server-sent events", e.Message, "DataAsString exception message");

            AssertThrows<InvalidOperationException>(() =>
            {
                Stream? data = response.Data;
            });

            AssertThrows<InvalidOperationException>(() =>
            {
                byte[]? data = response.DataAsBytes;
            });

            AssertThrows<InvalidOperationException>(() =>
            {
                SamplePayload payload = response.DataFromJson<SamplePayload>();
            });

            ServerSentEvent? evt = await response.ReadEventAsync().ConfigureAwait(false);
            AssertNotNull(evt, "event");
            AssertEqual("hello", evt!.Data ?? string.Empty, "event.Data");
        }

        private static async Task TestChunkedDirectFlagFalseDisablesReadChunkAsync()
        {
            using RestResponse response = CreateChunkedResponse(ChunkedTestPayloads.Xml);
            response.ChunkedTransferEncoding = false;

            InvalidOperationException e = await AssertThrowsAsync<InvalidOperationException>(async () =>
            {
                ChunkData? chunk = await response.ReadChunkAsync().ConfigureAwait(false);
            }).ConfigureAwait(false);

            AssertContains("not configured with chunked transfer encoding", e.Message, "ReadChunkAsync exception message");
            AssertEqual(ChunkedTestPayloads.Xml, response.DataAsString ?? string.Empty, "DataAsString");
        }

        private static async Task TestChunkedDirectFlagTrueEnablesReadChunkAsync()
        {
            using RestResponse response = CreateSyntheticResponse(HttpMethod.Get, HttpStatusCode.OK, "text/plain", "alpha\nbeta");
            AssertEqual(false, response.ChunkedTransferEncoding, "ChunkedTransferEncoding before");
            response.ChunkedTransferEncoding = true;

            ChunkData? first = await response.ReadChunkAsync().ConfigureAwait(false);
            ChunkData? second = await response.ReadChunkAsync().ConfigureAwait(false);

            AssertEqual("alpha", Encoding.UTF8.GetString(first!.Data ?? Array.Empty<byte>()), "first data");
            AssertEqual("beta", Encoding.UTF8.GetString(second!.Data ?? Array.Empty<byte>()), "second data");
            AssertEqual(true, second.IsFinal, "second.IsFinal");
        }

        private static async Task TestChunkedDirectNonChunkedUnaffectedAsync()
        {
            using RestResponse response = CreateSyntheticResponse(HttpMethod.Get, HttpStatusCode.OK, "application/xml", ChunkedTestPayloads.Xml);

            AssertEqual(false, response.ChunkedTransferEncoding, "ChunkedTransferEncoding");
            AssertEqual(ChunkedTestPayloads.Xml, response.DataAsString ?? string.Empty, "DataAsString");

            await AssertThrowsAsync<InvalidOperationException>(async () =>
            {
                ChunkData? chunk = await response.ReadChunkAsync().ConfigureAwait(false);
            }).ConfigureAwait(false);
        }

        #endregion

        #region Live-Server-Tests

        private static async Task TestChunkedLiveXmlDataAsStringAsync(RequestTransportMode mode, CancellationToken cancellationToken)
        {
            await ExecuteWithRequestAsync(mode, "/chunked-xml", HttpMethod.Get, async (server, client, request, ct) =>
            {
                using RestResponse response = await request.SendAsync(ct).ConfigureAwait(false);

                AssertStatus(200, response.StatusCode);
                AssertEqual(true, response.ChunkedTransferEncoding, "ChunkedTransferEncoding");
                AssertEqual("application/xml", response.ContentType ?? string.Empty, "ContentType");
                AssertEqual(ChunkedTestPayloads.Xml, response.DataAsString ?? string.Empty, "DataAsString");
            }, cancellationToken).ConfigureAwait(false);
        }

        private static async Task TestChunkedLiveTextAsync(RequestTransportMode mode, string path, string expected, CancellationToken cancellationToken)
        {
            await ExecuteWithRequestAsync(mode, path, HttpMethod.Get, async (server, client, request, ct) =>
            {
                using RestResponse response = await request.SendAsync(ct).ConfigureAwait(false);

                AssertStatus(200, response.StatusCode);
                AssertEqual(true, response.ChunkedTransferEncoding, "ChunkedTransferEncoding");
                AssertEqual(expected, response.DataAsString ?? string.Empty, "DataAsString");
            }, cancellationToken).ConfigureAwait(false);
        }

        private static async Task TestChunkedLiveBytesAsync(RequestTransportMode mode, string path, byte[] expected, CancellationToken cancellationToken)
        {
            await ExecuteWithRequestAsync(mode, path, HttpMethod.Get, async (server, client, request, ct) =>
            {
                using RestResponse response = await request.SendAsync(ct).ConfigureAwait(false);

                AssertStatus(200, response.StatusCode);
                AssertEqual(true, response.ChunkedTransferEncoding, "ChunkedTransferEncoding");
                AssertBytesEqual(expected, response.DataAsBytes, "DataAsBytes");
            }, cancellationToken).ConfigureAwait(false);
        }

        private static async Task TestChunkedLiveJsonDataFromJsonAsync(RequestTransportMode mode, CancellationToken cancellationToken)
        {
            await ExecuteWithRequestAsync(mode, "/chunked-json", HttpMethod.Get, async (server, client, request, ct) =>
            {
                using RestResponse response = await request.SendAsync(ct).ConfigureAwait(false);

                AssertEqual(true, response.ChunkedTransferEncoding, "ChunkedTransferEncoding");
                SamplePayload payload = DeserializeJson<SamplePayload>(response);
                AssertEqual("chunked-json", payload.Name, "payload.Name");
                AssertEqual(42, payload.Value, "payload.Value");
            }, cancellationToken).ConfigureAwait(false);
        }

        private static async Task TestChunkedLiveDataStreamReadableAsync(RequestTransportMode mode, CancellationToken cancellationToken)
        {
            await ExecuteWithRequestAsync(mode, "/chunked-large", HttpMethod.Get, async (server, client, request, ct) =>
            {
                using RestResponse response = await request.SendAsync(ct).ConfigureAwait(false);

                AssertEqual(true, response.ChunkedTransferEncoding, "ChunkedTransferEncoding");
                Stream? data = response.Data;
                AssertNotNull(data, "Data");

                using MemoryStream ms = new MemoryStream();
                await data!.CopyToAsync(ms, 4096, ct).ConfigureAwait(false);
                AssertBytesEqual(ChunkedTestPayloads.Large, ms.ToArray(), "Data contents");
            }, cancellationToken).ConfigureAwait(false);
        }

        private static async Task TestChunkedLiveStringThenBytesConsistentAsync(RequestTransportMode mode, CancellationToken cancellationToken)
        {
            await ExecuteWithRequestAsync(mode, "/chunked-xml", HttpMethod.Get, async (server, client, request, ct) =>
            {
                using RestResponse response = await request.SendAsync(ct).ConfigureAwait(false);

                AssertEqual(ChunkedTestPayloads.Xml, response.DataAsString ?? string.Empty, "DataAsString");
                AssertEqual(ChunkedTestPayloads.Xml, response.DataAsString ?? string.Empty, "repeated DataAsString");
                AssertBytesEqual(Encoding.UTF8.GetBytes(ChunkedTestPayloads.Xml), response.DataAsBytes, "DataAsBytes");
            }, cancellationToken).ConfigureAwait(false);
        }

        private static async Task TestChunkedLiveEmptyBodyAsync(RequestTransportMode mode, CancellationToken cancellationToken)
        {
            await ExecuteWithRequestAsync(mode, "/chunked-empty", HttpMethod.Get, async (server, client, request, ct) =>
            {
                using RestResponse response = await request.SendAsync(ct).ConfigureAwait(false);

                AssertStatus(200, response.StatusCode);
                AssertEqual(true, response.ChunkedTransferEncoding, "ChunkedTransferEncoding");
                AssertEqual(string.Empty, response.DataAsString ?? "<null>", "DataAsString");
                AssertEqual(0, (response.DataAsBytes ?? new byte[] { 1 }).Length, "DataAsBytes length");
                AssertThrows<InvalidOperationException>(() =>
                {
                    SamplePayload payload = response.DataFromJson<SamplePayload>();
                });
            }, cancellationToken).ConfigureAwait(false);
        }

        private static async Task TestChunkedLiveErrorStatusBodyReadableAsync(RequestTransportMode mode, CancellationToken cancellationToken)
        {
            await ExecuteWithRequestAsync(mode, "/chunked-error", HttpMethod.Get, async (server, client, request, ct) =>
            {
                using RestResponse response = await request.SendAsync(ct).ConfigureAwait(false);

                AssertStatus(404, response.StatusCode);
                AssertEqual(true, response.ChunkedTransferEncoding, "ChunkedTransferEncoding");
                AssertEqual(ChunkedTestPayloads.ErrorXml, response.DataAsString ?? string.Empty, "DataAsString");
            }, cancellationToken).ConfigureAwait(false);
        }

        private static async Task TestChunkedLiveReadChunkThenDataThrowsAsync(RequestTransportMode mode, CancellationToken cancellationToken)
        {
            await ExecuteWithRequestAsync(mode, "/chunked", HttpMethod.Get, async (server, client, request, ct) =>
            {
                using RestResponse response = await request.SendAsync(ct).ConfigureAwait(false);

                ChunkData? first = await response.ReadChunkAsync(ct).ConfigureAwait(false);
                AssertNotNull(first, "first chunk");
                AssertEqual("Server chunk 0", Encoding.UTF8.GetString(first!.Data ?? Array.Empty<byte>()), "first data");

                AssertDataAccessorsRejected(response);

                ChunkData? second = await response.ReadChunkAsync(ct).ConfigureAwait(false);
                AssertEqual("Server chunk 1", Encoding.UTF8.GetString(second!.Data ?? Array.Empty<byte>()), "second data");
            }, cancellationToken).ConfigureAwait(false);
        }

        private static async Task TestChunkedLiveDataThenReadChunkThrowsAsync(RequestTransportMode mode, CancellationToken cancellationToken)
        {
            await ExecuteWithRequestAsync(mode, "/chunked", HttpMethod.Get, async (server, client, request, ct) =>
            {
                using RestResponse response = await request.SendAsync(ct).ConfigureAwait(false);

                AssertEqual(ChunkedTestPayloads.LineChunks, response.DataAsString ?? string.Empty, "DataAsString");

                InvalidOperationException e = await AssertThrowsAsync<InvalidOperationException>(async () =>
                {
                    ChunkData? chunk = await response.ReadChunkAsync(ct).ConfigureAwait(false);
                }).ConfigureAwait(false);

                AssertContains(BodyAlreadyAccessedMessage, e.Message, "ReadChunkAsync exception message");
            }, cancellationToken).ConfigureAwait(false);
        }

        private static async Task TestChunkedLiveChunkedRequestThenDataAsStringAsync(RequestTransportMode mode, CancellationToken cancellationToken)
        {
            await ExecuteWithRequestAsync(mode, "/chunked", HttpMethod.Post, async (server, client, request, ct) =>
            {
                request.ChunkedTransfer = true;

                await request.SendChunkAsync("Client chunk 0", false, ct).ConfigureAwait(false);
                using RestResponse response = await request.SendChunkAsync(Array.Empty<byte>(), true, ct).ConfigureAwait(false);

                AssertEqual(true, response.ChunkedTransferEncoding, "ChunkedTransferEncoding");
                AssertEqual(ChunkedTestPayloads.LineChunks, response.DataAsString ?? string.Empty, "DataAsString");
            }, cancellationToken).ConfigureAwait(false);
        }

        private static async Task TestChunkedLiveNonChunkedUnaffectedAsync(RequestTransportMode mode, CancellationToken cancellationToken)
        {
            await ExecuteWithRequestAsync(mode, "/text", HttpMethod.Get, async (server, client, request, ct) =>
            {
                using RestResponse response = await request.SendAsync(ct).ConfigureAwait(false);

                AssertEqual(false, response.ChunkedTransferEncoding, "ChunkedTransferEncoding");
                AssertEqual("Sample text response for testing", response.DataAsString ?? string.Empty, "DataAsString");

                await AssertThrowsAsync<InvalidOperationException>(async () =>
                {
                    ChunkData? chunk = await response.ReadChunkAsync(ct).ConfigureAwait(false);
                }).ConfigureAwait(false);
            }, cancellationToken).ConfigureAwait(false);
        }

        private static async Task TestChunkedRawIssueReproductionAsync(RequestTransportMode mode, CancellationToken cancellationToken)
        {
            // Byte-for-byte the response from the Python server in issue #15: one chunk holding the whole document.
            string body = "<?xml version=\"1.0\"?><ListBucketResult><Name>test</Name></ListBucketResult>";
            byte[] bodyBytes = Encoding.UTF8.GetBytes(body);
            byte[] raw = ChunkedTestPayloads.BuildRawChunkedResponse("HTTP/1.0 200 OK", "application/xml", bodyBytes, bodyBytes.Length);

            await ExecuteWithRawServerAsync(mode, raw, async (request, ct) =>
            {
                using RestResponse response = await request.SendAsync(ct).ConfigureAwait(false);

                AssertStatus(200, response.StatusCode);
                AssertEqual(true, response.ChunkedTransferEncoding, "ChunkedTransferEncoding");
                AssertEqual(body, response.DataAsString ?? string.Empty, "DataAsString");
            }, cancellationToken).ConfigureAwait(false);
        }

        private static async Task TestChunkedRawFramingAsync(
            RequestTransportMode mode,
            int chunkSize,
            string chunkExtension,
            string[]? trailers,
            bool lowercaseHex,
            CancellationToken cancellationToken)
        {
            byte[] body = Encoding.UTF8.GetBytes(ChunkedTestPayloads.XmlPretty + ChunkedTestPayloads.Utf8);
            byte[] raw = ChunkedTestPayloads.BuildRawChunkedResponse("HTTP/1.1 200 OK", "application/xml", body, chunkSize, chunkExtension, trailers, lowercaseHex);

            await ExecuteWithRawServerAsync(mode, raw, async (request, ct) =>
            {
                using RestResponse response = await request.SendAsync(ct).ConfigureAwait(false);

                AssertStatus(200, response.StatusCode);
                AssertEqual(true, response.ChunkedTransferEncoding, "ChunkedTransferEncoding");
                AssertBytesEqual(body, response.DataAsBytes, "DataAsBytes");
                AssertEqual(ChunkedTestPayloads.XmlPretty + ChunkedTestPayloads.Utf8, response.DataAsString ?? string.Empty, "DataAsString");
            }, cancellationToken).ConfigureAwait(false);
        }

        private static async Task TestChunkedRawJsonAsync(RequestTransportMode mode, CancellationToken cancellationToken)
        {
            byte[] raw = ChunkedTestPayloads.BuildRawChunkedResponse("HTTP/1.1 200 OK", "application/json", Encoding.UTF8.GetBytes(ChunkedTestPayloads.Json), 4);

            await ExecuteWithRawServerAsync(mode, raw, async (request, ct) =>
            {
                using RestResponse response = await request.SendAsync(ct).ConfigureAwait(false);

                AssertEqual(true, response.ChunkedTransferEncoding, "ChunkedTransferEncoding");
                SamplePayload payload = DeserializeJson<SamplePayload>(response);
                AssertEqual("chunked-json", payload.Name, "payload.Name");
                AssertEqual(42, payload.Value, "payload.Value");
            }, cancellationToken).ConfigureAwait(false);
        }

        private static async Task TestChunkedRawContentLengthControlAsync(RequestTransportMode mode, CancellationToken cancellationToken)
        {
            byte[] raw = ChunkedTestPayloads.BuildRawContentLengthResponse("application/xml", Encoding.UTF8.GetBytes(ChunkedTestPayloads.Xml));

            await ExecuteWithRawServerAsync(mode, raw, async (request, ct) =>
            {
                using RestResponse response = await request.SendAsync(ct).ConfigureAwait(false);

                AssertStatus(200, response.StatusCode);
                AssertEqual(false, response.ChunkedTransferEncoding, "ChunkedTransferEncoding");
                AssertEqual(ChunkedTestPayloads.Xml.Length, (int)(response.ContentLength ?? -1), "ContentLength");
                AssertEqual(ChunkedTestPayloads.Xml, response.DataAsString ?? string.Empty, "DataAsString");
            }, cancellationToken).ConfigureAwait(false);
        }

        #endregion

        #region Helpers

        private static async Task ExecuteWithRawServerAsync(
            RequestTransportMode mode,
            byte[] rawResponse,
            Func<RestRequest, CancellationToken, Task> executeAsync,
            CancellationToken cancellationToken)
        {
            await using RawHttpTestServer server = new RawHttpTestServer(rawResponse);
            HttpClient? client = null;

            try
            {
                string url = server.GetUrl("/bucket");

                if (mode == RequestTransportMode.External)
                {
                    client = new HttpClient();
                    using RestRequest external = new RestRequest(url, HttpMethod.Get, client);
                    await executeAsync(external, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    using RestRequest internalRequest = new RestRequest(url, HttpMethod.Get);
                    await executeAsync(internalRequest, cancellationToken).ConfigureAwait(false);
                }
            }
            finally
            {
                client?.Dispose();
            }
        }

        private static void AssertDataAccessorsRejected(RestResponse response)
        {
            InvalidOperationException e;

            e = AssertThrows<InvalidOperationException>(() =>
            {
                Stream? data = response.Data;
            });
            AssertContains(ChunkReadInProgressMessage, e.Message, "Data exception message");

            e = AssertThrows<InvalidOperationException>(() =>
            {
                string? data = response.DataAsString;
            });
            AssertContains(ChunkReadInProgressMessage, e.Message, "DataAsString exception message");

            e = AssertThrows<InvalidOperationException>(() =>
            {
                byte[]? data = response.DataAsBytes;
            });
            AssertContains(ChunkReadInProgressMessage, e.Message, "DataAsBytes exception message");

            e = AssertThrows<InvalidOperationException>(() =>
            {
                SamplePayload payload = response.DataFromJson<SamplePayload>();
            });
            AssertContains(ChunkReadInProgressMessage, e.Message, "DataFromJson exception message");
        }

        private static void AssertBytesEqual(byte[] expected, byte[]? actual, string label)
        {
            if (actual == null)
                throw new AssertionFailedException("Expected " + label + " to be non-null.");

            if (expected.Length != actual.Length)
                throw new AssertionFailedException("Expected " + label + " length to be " + expected.Length.ToString() + " but was " + actual.Length.ToString() + ".");

            for (int i = 0; i < expected.Length; i++)
            {
                if (expected[i] != actual[i])
                    throw new AssertionFailedException("Expected " + label + " byte " + i.ToString() + " to be " + expected[i].ToString() + " but was " + actual[i].ToString() + ".");
            }
        }

        #endregion
    }
}
