# Change Log

## v3.3.5

- Security update: System.Text.Json 10.0.16 (from 10.0.12), resolving two high-severity denial-of-service advisories: [CVE-2026-128145](https://github.com/advisories/GHSA-jhxf-6qff-p2jg) and [CVE-2026-136570](https://github.com/advisories/GHSA-mr7c-36pq-2g89)
- Remove `net6.0` from the README target framework list; the package does not include a .NET 6.0 build
- No public API changes

## v3.3.4

- Fix [#15](https://github.com/jchristn/RestWrapper/issues/15): `Data`, `DataAsString`, `DataAsBytes` and `DataFromJson<T>()` no longer throw for responses sent with `Transfer-Encoding: chunked`. The HTTP chunk framing is removed by `HttpClient`, so these accessors return the complete body, as they do for any other response
- `ChunkedTransferEncoding` is still set from the response header, and `ReadChunkAsync()` still works when it is true
- A response body is consumed one way only: the `Data*` accessors throw `InvalidOperationException` once `ReadChunkAsync()` has been called, and `ReadChunkAsync()` throws once a `Data*` accessor has been used
- Fix the shared test helpers `AssertThrows`/`AssertThrowsAsync`, which passed without an exception when the expected type was `InvalidOperationException`
- Add 70 test cases (210 total) for chunked response bodies: synthetic responses, a Watson server sending real chunked framing, and a raw-socket server covering the issue #15 reproduction, one-byte chunks, lowercase hex sizes, chunk extensions and trailers

## v3.3.2

- Dependency updates: System.Text.Json 10.0.12 and Timestamps 1.0.13
- Test dependency updates: NUnit 5.0.0, NUnit.Analyzers 4.15.0, NUnit3TestAdapter 6.3.0, Microsoft.NET.Test.Sdk 18.10.1, coverlet.collector 10.1.0, Touchstone 0.2.0, Watson 7.2.2
- All 140 shared test cases pass under the console, xUnit and NUnit runners on .NET 8.0 and 10.0; no public API changes

## v3.3.1

- `RestResponse.Headers` keeps repeated response headers as separate values, so `Headers.GetValues("Set-Cookie")` returns one entry per cookie instead of a single comma-joined string that cannot be split safely (cookie `Expires` dates contain commas)
- `Headers[name]` and `Headers.Get(name)` still return the comma-joined value, unchanged from earlier versions
- Add a `ResponseHeaders` test suite covering repeated, single, comma-containing and missing headers, both on `RestResponse` directly and through `RestRequest.SendAsync`

## v3.3.0

- Dependency updates: System.Text.Json 10.0.11 and Timestamps 1.0.12
- Expanded positive and negative test coverage; no public API changes

## v3.2.0

- Add constructor overloads that accept a caller-supplied `HttpClient`
- Keep caller-supplied clients caller-owned; `RestRequest` will not dispose them
- Apply authorization and custom headers at the request-message level so shared clients do not leak per-request state
- Reject RestWrapper-owned transport settings when a caller-supplied `HttpClient` is used
- Improve chunk-read cancellation behavior
- Normalize SSE multiline payload handling and improve SSE read cancellation behavior
- Fix `RestRequest.ToString()` header rendering
- Consolidate automated tests into Touchstone shared suites with console, xUnit, and NUnit runners
- Expand the automated surface to 120 shared test cases across internal/external client modes, streaming behaviors, parser edge cases, and helper utilities

## v3.1.x

- Minor breaking changes
- Better internal support for chunked-transfer encoding
- Remove non-async methods

## v3.0.x

- Minor breaking changes
- Migration from ```HttpWebRequest``` to ```HttpClient```
- Strong naming
- Retrieve query elements from ```RestRequest.Query``` property

## Previous Versions

v2.3.x

- Remove Newtonsoft.JSON dependency, now leveraging ```System.Text.Json``` by default
- Add support for implementing your own deserializer

v2.2.x

- RestResponse ```DataAsBytes``` and ```DataAsString``` properties
- Additional constructors
- Support for sending ```x-www-form-urlencoded``` data (```Send(Dictionary<string, string>)```)
- Dependency update

v2.1.5

- Additional constructors

v2.1.4

- ToString() method on RestRequest
- Retarget to support .NET Standard 2.0, .NET Core 2.0, and .NET Framework 4.5.1

v2.1.3

- Added RestRequest.Timeout parameter (in milliseconds)

v2.1.2

- Fix misnamed content-length parameter

v2.1.1

- XML documentation

v2.1.0

- Breaking changes
- Additional Send() methods including strings
- Better support for async operations and internally using async

v2.0.x

- Breaking changes, major refactor
- Support for streams (in addition to byte arrays)
- Added SendAsync methods for both byte arrays and streams


