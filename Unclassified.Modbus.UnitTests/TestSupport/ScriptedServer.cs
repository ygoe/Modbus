using System.Net;
using System.Net.Sockets;

namespace Unclassified.Modbus.UnitTests.TestSupport;

/// <summary>
/// A TCP listener on the loopback interface that a test scripts as a Modbus TCP server, and the
/// clients that connect to it.
/// </summary>
internal sealed class ScriptedServer : IDisposable
{
	#region Private data

	/// <summary>
	/// The cancellation token of the current test.
	/// </summary>
	private readonly CancellationToken cancellationToken;

	/// <summary>
	/// The listener that the clients connect to.
	/// </summary>
	private readonly TcpListener listener;

	#endregion Private data

	#region Constructors

	/// <summary>
	/// Starts the listener on an available port.
	/// </summary>
	/// <param name="cancellationToken">The cancellation token of the current test.</param>
	public ScriptedServer(CancellationToken cancellationToken)
	{
		this.cancellationToken = cancellationToken;
		listener = new TcpListener(IPAddress.IPv6Loopback, 0);
		listener.Start();
	}

	#endregion Constructors

	#region Public methods

	/// <summary>
	/// Accepts the next connection to the listener.
	/// </summary>
	public async Task<TcpClient> Accept()
	{
		using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		cts.CancelAfter(TcpHelper.NetworkTimeout);
		var server = await listener.AcceptTcpClientAsync(cts.Token);
		// Send each segment written by a test immediately
		server.NoDelay = true;
		return server;
	}

	/// <summary>
	/// Creates a client that connects to the listener.
	/// </summary>
	public ModbusClient CreateClient(
		bool ignoreTransactionIdMismatch = false,
		TimeSpan? responseTimeout = null,
		int retryCount = 0)
	{
		int port = ((IPEndPoint)listener.LocalEndpoint).Port;
		var connectionFactory = new ModbusTcpConnectionFactory("::1", port, ignoreTransactionIdMismatch);
		return new ModbusClient(connectionFactory, null)
		{
			ResponseTimeout = responseTimeout ?? TcpHelper.NetworkTimeout,
			ExceptionRetryDelay = TimeSpan.Zero,
			RetryCount = retryCount
		};
	}

	/// <summary>
	/// Opens a connection to the listener without a client, so that a test can observe its
	/// socket.
	/// </summary>
	public async Task<ModbusTcpConnection> Connect(bool ignoreTransactionIdMismatch = false)
	{
		int port = ((IPEndPoint)listener.LocalEndpoint).Port;
		var connectionFactory = new ModbusTcpConnectionFactory("::1", port, ignoreTransactionIdMismatch);
		return (ModbusTcpConnection)await connectionFactory.GetConnection(null, cancellationToken);
	}

	/// <summary>
	/// Stops the listener.
	/// </summary>
	public void Dispose()
	{
		listener.Dispose();
	}

	/// <summary>
	/// Reads input register 5 of device 1.
	/// </summary>
	public async Task<ushort> ReadRegister(ModbusClient client)
	{
		var objects = await client.Read(
			ModbusObjectType.InputRegister, 1, new ModbusRange(5), cancellationToken);
		return objects.GetUInt16(5);
	}

	/// <summary>
	/// Reads a request frame from the stream and returns its transaction ID.
	/// </summary>
	public static async Task<ushort> ReadRequest(NetworkStream stream)
	{
		byte[] header = await TcpHelper.ReadExactly(stream, 6);
		await TcpHelper.ReadExactly(stream, header[4] << 8 | header[5]);
		return (ushort)(header[0] << 8 | header[1]);
	}

	/// <summary>
	/// Writes the segments to the stream with a pause after each, so that the client receives them
	/// separately.
	/// </summary>
	public async Task WriteSegments(NetworkStream stream, params byte[][] segments)
	{
		foreach (byte[] segment in segments)
		{
			await stream.WriteAsync(segment, cancellationToken);
			await Task.Delay(50, cancellationToken);
		}
	}

	#endregion Public methods
}
