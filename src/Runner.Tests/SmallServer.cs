// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ToolRunner.Tests;

// The stand-in for the game's DevBench: a small HTTP server on this PC, one request to a connection, as a mod's own server is.
// (Not .NET's HttpListener: that one is Windows' web service, which wants its address allowed on some PCs and is not whole
// everywhere the tests run.) It reads a request by the length it names and answers with JSON
sealed class SmallServer : IDisposable
{
	readonly TcpListener _listener = new(IPAddress.Loopback, 0);
	volatile bool _stopped;

	public SmallServer() => _listener.Start();

	public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

	// every request answered by a_reply (its path, its body -> the answer's body) until Stop
	public Task Serve(Func<string, string, string> a_reply) => Serve((path, body) => (200, a_reply(path, body)));

	// ... with the answer's status too (DevBench refuses with 400 and 404, and its reason as "error")
	public Task Serve(Func<string, string, (int Status, string Body)> a_reply) => Task.Run(() => {
		while (!_stopped) {
			try {
				using var client = _listener.AcceptTcpClient();
				using var stream = client.GetStream();
				if (Take(stream) is var (path, body)) {
					var (status, said) = a_reply(path, body);
					var answer = Encoding.UTF8.GetBytes(said);
					stream.Write(Encoding.ASCII.GetBytes($"HTTP/1.1 {status} {(status == 200 ? "OK" : "Refused")}\r\nContent-Type: application/json\r\nContent-Length: {answer.Length}\r\nConnection: close\r\n\r\n"));
					stream.Write(answer);
				}
			} catch (Exception e) when (e is SocketException or IOException or ObjectDisposedException or InvalidOperationException) {
				// (the program let go of its request, or the server was stopped)
			}
		}
	});

	static (string Path, string Body)? Take(Stream a_stream)
	{
		var head = new List<byte>();
		while (!(head.Count >= 4 && head[^4] == '\r' && head[^3] == '\n' && head[^2] == '\r' && head[^1] == '\n')) {
			var b = a_stream.ReadByte();
			if (b < 0) {
				return null;
			}
			head.Add((byte)b);
		}
		var lines = Encoding.ASCII.GetString([.. head]).Split("\r\n");
		var length = lines.Select(l => l.Split(':', 2)).Where(l => l.Length == 2 && l[0].Equals("Content-Length", StringComparison.OrdinalIgnoreCase)).Select(l => int.Parse(l[1].Trim(), System.Globalization.CultureInfo.InvariantCulture)).FirstOrDefault(-1);
		if (length < 0) {
			throw new InvalidDataException("the request names no length: a small server cannot read it");
		}
		var body = new byte[length];
		a_stream.ReadExactly(body);
		return (lines[0].Split(' ')[1], Encoding.UTF8.GetString(body));
	}

	public void Stop()
	{
		_stopped = true;
		_listener.Stop();
	}

	public void Dispose()
	{
		Stop();
		_listener.Dispose();
	}
}
