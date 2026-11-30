using System.Net;
using System.Net.Sockets;
using static Unclassified.Modbus.UnitTests.TestSupport.TcpHelper;

namespace Unclassified.Modbus.UnitTests;

/// <summary>
/// Shows how <see cref="ModbusTcpListener"/> handles the frames it receives over raw TCP
/// connections on the loopback interface.
/// </summary>
[TestClass]
public class ModbusTcpListenerConnectionShould
{
	#region Private data

	/// <summary>
	/// The request handler of the listener.
	/// </summary>
	private MemoryRequestHandler handler = null!;

	/// <summary>
	/// The listener that is started for each test.
	/// </summary>
	private ModbusTcpListener listener = null!;

	#endregion Private data

	#region Test initialization and cleanup

	/// <summary>
	/// Starts the listener on an available port.
	/// </summary>
	[TestInitialize]
	public async Task StartListener()
	{
		handler = new MemoryRequestHandler();
		listener = await TcpHelper.StartListener(handler);
	}

	/// <summary>
	/// Stops the listener and closes the remaining connections.
	/// </summary>
	[TestCleanup]
	public async Task StopListener()
	{
		using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(1));
		await listener.StopAsync(cts.Token);
		listener.Dispose();
	}

	#endregion Test initialization and cleanup

	#region Raw connections

	/// <summary>
	/// Checks that requests sent together are responded to in order with their transaction IDs.
	/// </summary>
	[TestMethod]
	public async Task RespondToPipelinedRequestsInOrder()
	{
		handler.InputRegisters[5] = 0x0505;
		handler.InputRegisters[6] = 0x0606;
		using var tcpClient = await ConnectRaw();
		var stream = tcpClient.GetStream();

		await stream.WriteAsync(
			(byte[])[
				.. MakeFrame(0x1234, [1, 4, 0x00, 0x05, 0x00, 0x01]),
				.. MakeFrame(0x1235, [1, 4, 0x00, 0x06, 0x00, 0x01])
			],
			TestContext.CancellationToken);
		byte[] responses = await ReadExactly(stream, 2 * 11);

		byte[] expected =
		[
			0x12, 0x34, 0x00, 0x00, 0x00, 0x05, 1, 4, 2, 0x05, 0x05,
			0x12, 0x35, 0x00, 0x00, 0x00, 0x05, 1, 4, 2, 0x06, 0x06
		];
		CollectionAssert.AreEqual(expected, responses);
	}

	/// <summary>
	/// Checks that a request with another protocol ID is ignored and the connection stays usable.
	/// </summary>
	[TestMethod]
	public async Task IgnoreRequestWithOtherProtocolId()
	{
		handler.InputRegisters[5] = 0x0505;
		using var tcpClient = await ConnectRaw();
		var stream = tcpClient.GetStream();

		byte[] otherProtocolFrame =
			[0x00, 0x01, 0x00, 0x01, 0x00, 0x06, 1, 4, 0x00, 0x05, 0x00, 0x01];
		await stream.WriteAsync(otherProtocolFrame, TestContext.CancellationToken);
		await stream.WriteAsync(MakeFrame(0x0002, [1, 4, 0x00, 0x05, 0x00, 0x01]), TestContext.CancellationToken);
		byte[] response = await ReadExactly(stream, 11);

		CollectionAssert.AreEqual(MakeFrame(0x0002, [1, 4, 2, 0x05, 0x05]), response);
	}

	/// <summary>
	/// Checks that an invalid length in the header closes the connection.
	/// </summary>
	[TestMethod]
	public async Task CloseConnectionAfterInvalidLength()
	{
		using var tcpClient = await ConnectRaw();
		var stream = tcpClient.GetStream();

		await stream.WriteAsync((byte[])[0x00, 0x01, 0x00, 0x00, 0x01, 0x00], TestContext.CancellationToken);

		await AssertClosed(stream);
	}

	/// <summary>
	/// Checks that a request that is not completed in time closes the connection.
	/// </summary>
	[TestMethod]
	public async Task CloseConnectionAfterIncompleteRequestTimeout()
	{
		await ReplaceListener(handler, incompleteRequestTimeout: TimeSpan.FromMilliseconds(200));
		using var tcpClient = await ConnectRaw();
		var stream = tcpClient.GetStream();

		await stream.WriteAsync((byte[])[0x00, 0x01, 0x00, 0x00, 0x00, 0x06, 1], TestContext.CancellationToken);

		await AssertClosed(stream);
	}

	/// <summary>
	/// Checks that the connection is closed when the handler requests it.
	/// </summary>
	[TestMethod]
	public async Task CloseConnectionWhenHandlerRequestsIt()
	{
		await ReplaceListener(new ClosingRequestHandler());
		using var tcpClient = await ConnectRaw();
		var stream = tcpClient.GetStream();

		await stream.WriteAsync(MakeFrame(0x0001, [1, 4, 0x00, 0x00, 0x00, 0x01]), TestContext.CancellationToken);

		await AssertClosed(stream);
	}

	/// <summary>
	/// Checks that stopping the listener closes open connections after the graceful period.
	/// </summary>
	[TestMethod]
	public async Task CloseOpenConnectionsWhenStopped()
	{
		handler.InputRegisters[0] = 0;
		using var tcpClient = await ConnectRaw();
		var stream = tcpClient.GetStream();
		await stream.WriteAsync(MakeFrame(0x0001, [1, 4, 0x00, 0x00, 0x00, 0x01]), TestContext.CancellationToken);
		await ReadExactly(stream, 11);
		using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

		await listener.StopAsync(cts.Token).WaitAsync(NetworkTimeout, TestContext.CancellationToken);

		await AssertClosed(stream);
		Assert.IsNull(listener.LocalEndPoint);
	}

	#endregion Raw connections

	#region Helper methods

	/// <summary>
	/// Stops the current listener and starts a new one with the specified settings.
	/// </summary>
	private async Task ReplaceListener(
		ModbusRequestHandler requestHandler,
		TimeSpan? incompleteRequestTimeout = null)
	{
		await listener.StopAsync(CancellationToken.None);
		listener.Dispose();
		listener = await TcpHelper.StartListener(
			requestHandler,
			incompleteRequestTimeout);
	}

	/// <summary>
	/// Opens a TCP connection to the listener.
	/// </summary>
	private async Task<TcpClient> ConnectRaw()
	{
		var tcpClient = new TcpClient(AddressFamily.InterNetworkV6);
		await tcpClient.ConnectAsync(
			IPAddress.IPv6Loopback, listener.LocalEndPoint!.Port, TestContext.CancellationToken);
		return tcpClient;
	}

	#endregion Helper methods

	#region Properties

	/// <summary>
	/// Gets or sets the context of the current test.
	/// </summary>
	public TestContext TestContext { get; set; }

	#endregion Properties

	#region Private classes

	/// <summary>
	/// A request handler that closes the connection in response to every request.
	/// </summary>
	private class ClosingRequestHandler : ModbusRequestHandler
	{
		/// <summary>
		/// Requests to close the connection.
		/// </summary>
		public override Task<int> HandleRequest(
			ReadOnlyMemory<byte> requestBody,
			Memory<byte> responseBody,
			CancellationToken cancellationToken = default)
		{
			return Task.FromResult(-1);
		}
	}

	#endregion Private classes
}
