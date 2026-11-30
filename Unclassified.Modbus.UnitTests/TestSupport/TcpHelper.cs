using System.Net;
using System.Net.Sockets;

namespace Unclassified.Modbus.UnitTests.TestSupport;

/// <summary>
/// Starts listeners and sends and receives Modbus TCP frames over raw connections.
/// </summary>
internal static class TcpHelper
{
	#region Properties

	/// <summary>
	/// Gets the maximum time to wait for a network operation that is expected to complete.
	/// </summary>
	public static TimeSpan NetworkTimeout { get; } = TimeSpan.FromSeconds(5);

	#endregion Properties

	#region Public methods

	/// <summary>
	/// Checks that the remote side closes the connection without sending more data.
	/// </summary>
	public static async Task AssertClosed(NetworkStream stream)
	{
		using var cts = new CancellationTokenSource(NetworkTimeout);
		int length;
		try
		{
			length = await stream.ReadAsync(new byte[16], cts.Token);
		}
		catch (IOException)
		{
			// Connection reset
			return;
		}
		Assert.AreEqual(0, length, "Data received instead of closing the connection");
	}

	/// <summary>
	/// Creates a Modbus TCP message frame with the specified transaction ID and body.
	/// </summary>
	public static byte[] MakeFrame(ushort transactionId, byte[] body) =>
		MakeFrame(transactionId, 0, body.Length, body);

	/// <summary>
	/// Creates a Modbus TCP message frame with the specified header values and body, which may be
	/// invalid.
	/// </summary>
	public static byte[] MakeFrame(ushort transactionId, int protocolId, int length, byte[] body) =>
	[
		(byte)(transactionId >> 8),
		(byte)(transactionId & 0xff),
		(byte)(protocolId >> 8),
		(byte)(protocolId & 0xff),
		(byte)(length >> 8),
		(byte)(length & 0xff),
		.. body
	];

	/// <summary>
	/// Reads the specified number of bytes from the stream.
	/// </summary>
	public static async Task<byte[]> ReadExactly(NetworkStream stream, int count)
	{
		using var cts = new CancellationTokenSource(NetworkTimeout);
		byte[] buffer = new byte[count];
		await stream.ReadExactlyAsync(buffer, cts.Token);
		return buffer;
	}

	/// <summary>
	/// Waits until the specified number of bytes has arrived at the socket of the connection.
	/// </summary>
	public static async Task WaitForArrival(ModbusTcpConnection connection, int count)
	{
		using var cts = new CancellationTokenSource(NetworkTimeout);
		while (connection.AvailableByteCount < count)
		{
			await Task.Delay(10, cts.Token);
		}
	}

	/// <summary>
	/// Starts a listener on an available port.
	/// </summary>
	/// <param name="requestHandler">The request handler of the listener.</param>
	/// <param name="incompleteRequestTimeout">The incomplete request timeout, or null for the
	///   default.</param>
	/// <param name="address">The IP address to listen on, or null for the IPv6 loopback
	///   address.</param>
	/// <returns>The started listener.</returns>
	public static async Task<ModbusTcpListener> StartListener(
		ModbusRequestHandler requestHandler,
		TimeSpan? incompleteRequestTimeout = null,
		IPAddress? address = null)
	{
		var listener = new ModbusTcpListener(requestHandler, null)
		{
			IPAddress = address ?? IPAddress.IPv6Loopback,
			Port = 0
		};
		if (incompleteRequestTimeout != null)
			listener.IncompleteRequestTimeout = incompleteRequestTimeout.Value;
		await listener.StartAsync(CancellationToken.None);
		return listener;
	}

	#endregion Public methods
}
