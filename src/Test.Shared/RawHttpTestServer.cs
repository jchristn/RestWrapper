namespace Test.Shared
{
    using System;
    using System.Net;
    using System.Net.Sockets;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Minimal loopback HTTP/1.1 server that answers every request with the same raw bytes, written exactly as given.
    /// Used to control HTTP chunk framing byte-for-byte, independent of any web server framework.
    /// </summary>
    public class RawHttpTestServer : IDisposable, IAsyncDisposable
    {
        private readonly TcpListener _Listener;
        private readonly byte[] _Response;
        private readonly CancellationTokenSource _TokenSource = new CancellationTokenSource();
        private readonly Task _AcceptTask;
        private bool _Disposed = false;

        /// <summary>
        /// Base URL for the running server.
        /// </summary>
        public string BaseUrl { get; }

        /// <summary>
        /// Start a server that replies to every request with the supplied bytes and then closes the connection.
        /// </summary>
        /// <param name="response">Complete raw HTTP response, including status line and headers.</param>
        public RawHttpTestServer(byte[] response)
        {
            _Response = response ?? throw new ArgumentNullException(nameof(response));
            _Listener = new TcpListener(IPAddress.Loopback, 0);
            _Listener.Start();
            BaseUrl = "http://127.0.0.1:" + ((IPEndPoint)_Listener.LocalEndpoint).Port.ToString();
            _AcceptTask = Task.Run(AcceptLoopAsync);
        }

        /// <summary>
        /// Build an absolute URL for a server-relative path.
        /// </summary>
        /// <param name="path">Relative path.</param>
        /// <returns>Absolute URL.</returns>
        public string GetUrl(string path)
        {
            if (String.IsNullOrEmpty(path)) path = "/";
            if (!path.StartsWith("/")) path = "/" + path;
            return BaseUrl + path;
        }

        /// <summary>
        /// Dispose the server.
        /// </summary>
        public void Dispose()
        {
            if (_Disposed) return;
            _Disposed = true;
            _TokenSource.Cancel();
            _Listener.Stop();

            try
            {
                _AcceptTask.Wait(TimeSpan.FromSeconds(5));
            }
            catch (AggregateException)
            {
            }

            _TokenSource.Dispose();
        }

        /// <summary>
        /// Dispose the server asynchronously.
        /// </summary>
        /// <returns>Completed value task.</returns>
        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }

        private async Task AcceptLoopAsync()
        {
            while (!_TokenSource.IsCancellationRequested)
            {
                TcpClient client;

                try
                {
                    client = await _Listener.AcceptTcpClientAsync(_TokenSource.Token).ConfigureAwait(false);
                }
                catch (Exception e) when (e is OperationCanceledException || e is SocketException || e is ObjectDisposedException)
                {
                    return;
                }

                _ = Task.Run(() => HandleClientAsync(client));
            }
        }

        private async Task HandleClientAsync(TcpClient client)
        {
            using (client)
            {
                try
                {
                    NetworkStream stream = client.GetStream();
                    await ReadRequestHeadersAsync(stream).ConfigureAwait(false);
                    await stream.WriteAsync(_Response, 0, _Response.Length, _TokenSource.Token).ConfigureAwait(false);
                    await stream.FlushAsync(_TokenSource.Token).ConfigureAwait(false);
                    client.Client.Shutdown(SocketShutdown.Send);
                }
                catch (Exception e) when (e is OperationCanceledException || e is SocketException || e is System.IO.IOException || e is ObjectDisposedException)
                {
                }
            }
        }

        private async Task ReadRequestHeadersAsync(NetworkStream stream)
        {
            // Read until the blank line that ends the request headers.  Test requests are GETs without bodies.
            byte[] buffer = new byte[1];
            int matched = 0;
            byte[] terminator = new byte[] { (byte)'\r', (byte)'\n', (byte)'\r', (byte)'\n' };

            while (matched < terminator.Length)
            {
                int read = await stream.ReadAsync(buffer, 0, 1, _TokenSource.Token).ConfigureAwait(false);
                if (read == 0) return;
                matched = buffer[0] == terminator[matched] ? matched + 1 : (buffer[0] == terminator[0] ? 1 : 0);
            }
        }
    }
}
