using static Unclassified.Modbus.UnitTests.TestSupport.TcpHelper;

namespace Unclassified.Modbus.UnitTests;

/// <summary>
/// Shows how <see cref="ModbusTcpConnection"/> matches responses to requests, tested through a
/// <see cref="ModbusClient"/> with a scripted server over the loopback interface.
/// </summary>
/// <remarks>
/// The tests of late responses that arrive before the next request use the connection directly,
/// so that they can wait until the late bytes have arrived at its socket.
/// </remarks>
[TestClass]
public class ModbusTcpConnectionShould
{
	#region Private data

	/// <summary>
	/// The response timeout of the client for tests that let a request time out.
	/// </summary>
	private static readonly TimeSpan shortResponseTimeout = TimeSpan.FromMilliseconds(500);

	/// <summary>
	/// The request body to read input register 5.
	/// </summary>
	private static readonly byte[] requestBody = [1, 4, 0x00, 0x05, 0x00, 0x01];

	/// <summary>
	/// The response body to reading input register 5 that the tests expect.
	/// </summary>
	private static readonly byte[] responseBody = [1, 4, 2, 0x05, 0x05];

	/// <summary>
	/// The response body to reading input register 5 that the client must not accept.
	/// </summary>
	private static readonly byte[] lateResponseBody = [1, 4, 2, 0x09, 0x09];

	/// <summary>
	/// The server that the client connects to.
	/// </summary>
	private ScriptedServer server = null!;

	#endregion Private data

	#region Test initialization and cleanup

	/// <summary>
	/// Starts the server on an available port.
	/// </summary>
	[TestInitialize]
	public void StartServer()
	{
		server = new ScriptedServer(TestContext.CancellationToken);
	}

	/// <summary>
	/// Stops the server.
	/// </summary>
	[TestCleanup]
	public void StopServer()
	{
		server.Dispose();
	}

	#endregion Test initialization and cleanup

	#region Transaction IDs

	/// <summary>
	/// Checks that a response with another transaction ID that arrives together with the matching
	/// response is discarded.
	/// </summary>
	[TestMethod]
	public async Task DiscardOtherTransactionIdInSameSegment()
	{
		using var client = server.CreateClient();
		var readTask = server.ReadRegister(client);
		using var serverClient = await server.Accept();
		var stream = serverClient.GetStream();
		ushort transactionId = await ScriptedServer.ReadRequest(stream);

		await stream.WriteAsync(
			(byte[])[
				.. MakeFrame(unchecked((ushort)(transactionId - 1)), lateResponseBody),
				.. MakeFrame(transactionId, responseBody)
			],
			TestContext.CancellationToken);

		Assert.AreEqual((ushort)0x0505, await readTask);
	}

	/// <summary>
	/// Checks that a response with another transaction ID is discarded when the matching response
	/// follows separately and split into multiple segments.
	/// </summary>
	[TestMethod]
	public async Task DiscardOtherTransactionIdBeforeSplitResponse()
	{
		using var client = server.CreateClient();
		var readTask = server.ReadRegister(client);
		using var serverClient = await server.Accept();
		var stream = serverClient.GetStream();
		ushort transactionId = await ScriptedServer.ReadRequest(stream);
		byte[] frame = MakeFrame(transactionId, responseBody);

		await server.WriteSegments(
			stream,
			MakeFrame(unchecked((ushort)(transactionId - 1)), lateResponseBody),
			frame[..3],
			frame[3..8],
			frame[8..]);

		Assert.AreEqual((ushort)0x0505, await readTask);
	}

	/// <summary>
	/// Checks that transaction IDs are not reset by a new connection of a new client.
	/// </summary>
	[TestMethod]
	public async Task ContinueTransactionIdsAcrossConnections()
	{
		ushort firstTransactionId = await ReadWithNewClient();
		ushort secondTransactionId = await ReadWithNewClient();

		Assert.IsGreaterThan(firstTransactionId, secondTransactionId);
	}

	/// <summary>
	/// Checks that the transaction ID continues at 0 after 0xffff.
	/// </summary>
	[TestMethod, DoNotParallelize]
	public async Task WrapTransactionIdAfterMaximum()
	{
		int originalTransactionId = ModbusTcpConnection.LastTransactionId;
		try
		{
			ModbusTcpConnection.LastTransactionId = 0xffff;

			ushort transactionId = await ReadWithNewClient();

			Assert.AreEqual((ushort)0, transactionId);
		}
		finally
		{
			ModbusTcpConnection.LastTransactionId = originalTransactionId;
		}
	}

	/// <summary>
	/// Checks that a response with another transaction ID is accepted if transaction IDs are
	/// ignored.
	/// </summary>
	[TestMethod]
	public async Task AcceptOtherTransactionIdWhenIgnored()
	{
		using var client = server.CreateClient(ignoreTransactionIdMismatch: true);
		var readTask = server.ReadRegister(client);
		using var serverClient = await server.Accept();
		var stream = serverClient.GetStream();
		ushort transactionId = await ScriptedServer.ReadRequest(stream);

		await stream.WriteAsync(
			MakeFrame(unchecked((ushort)(transactionId + 100)), responseBody),
			TestContext.CancellationToken);

		Assert.AreEqual((ushort)0x0505, await readTask);
	}

	#endregion Transaction IDs

	#region Connection loss

	/// <summary>
	/// Checks that the request is repeated on a new connection after the server closed the
	/// connection while the client waited for the response.
	/// </summary>
	[TestMethod]
	public async Task ReconnectAfterServerClosedConnection()
	{
		using var client = server.CreateClient(retryCount: 1);
		var readTask = server.ReadRegister(client);
		using (var firstServerClient = await server.Accept())
		{
			await ScriptedServer.ReadRequest(firstServerClient.GetStream());
		}

		using var serverClient = await server.Accept();
		var stream = serverClient.GetStream();
		ushort transactionId = await ScriptedServer.ReadRequest(stream);
		await stream.WriteAsync(MakeFrame(transactionId, responseBody), TestContext.CancellationToken);

		Assert.AreEqual((ushort)0x0505, await readTask);
	}

	#endregion Connection loss

	#region Late responses

	/// <summary>
	/// Checks that a late response that was received before the next request is discarded, even
	/// if transaction IDs are ignored.
	/// </summary>
	[TestMethod]
	public async Task DiscardLateResponseReceivedBeforeRequest()
	{
		var connection = await server.Connect(ignoreTransactionIdMismatch: true);
		try
		{
			using var serverClient = await server.Accept();
			var stream = serverClient.GetStream();
			var timedOutTask = SendRequest(connection, shortResponseTimeout);
			ushort lateTransactionId = await ScriptedServer.ReadRequest(stream);
			// Base type only: NetworkStream leaves the type of its cancellation exception open
			await Assert.ThrowsAsync<OperationCanceledException>(() => timedOutTask);
			byte[] lateFrame = MakeFrame(lateTransactionId, lateResponseBody);
			await stream.WriteAsync(lateFrame, TestContext.CancellationToken);
			await WaitForArrival(connection, lateFrame.Length);

			var responseTask = SendRequest(connection, NetworkTimeout);
			ushort transactionId = await ScriptedServer.ReadRequest(stream);
			await stream.WriteAsync(
				MakeFrame(transactionId, responseBody),
				TestContext.CancellationToken);

			CollectionAssert.AreEqual(responseBody, await responseTask);
		}
		finally
		{
			connection.Close();
		}
	}

	/// <summary>
	/// Checks that a late response that was partially received before the next request is
	/// discarded, even if transaction IDs are ignored.
	/// </summary>
	[TestMethod]
	public async Task DiscardLateResponsePartiallyReceivedBeforeRequest()
	{
		var connection = await server.Connect(ignoreTransactionIdMismatch: true);
		try
		{
			using var serverClient = await server.Accept();
			var stream = serverClient.GetStream();
			var timedOutTask = SendRequest(connection, shortResponseTimeout);
			ushort lateTransactionId = await ScriptedServer.ReadRequest(stream);
			// Base type only: NetworkStream leaves the type of its cancellation exception open
			await Assert.ThrowsAsync<OperationCanceledException>(() => timedOutTask);
			byte[] lateFrame = MakeFrame(lateTransactionId, lateResponseBody);
			await stream.WriteAsync(lateFrame.AsMemory(0, 4), TestContext.CancellationToken);
			await WaitForArrival(connection, 4);

			var responseTask = SendRequest(connection, NetworkTimeout);
			ushort transactionId = await ScriptedServer.ReadRequest(stream);
			await stream.WriteAsync(
				(byte[])[.. lateFrame[4..], .. MakeFrame(transactionId, responseBody)],
				TestContext.CancellationToken);

			CollectionAssert.AreEqual(responseBody, await responseTask);
		}
		finally
		{
			connection.Close();
		}
	}

	/// <summary>
	/// Checks that the rest of a response that was incomplete when its request timed out is not
	/// mistaken for the start of the next response.
	/// </summary>
	[TestMethod]
	public async Task DiscardRestOfIncompleteResponseAfterTimeout()
	{
		using var client = server.CreateClient(responseTimeout: shortResponseTimeout);
		var readTask = server.ReadRegister(client);
		using var serverClient = await server.Accept();
		var stream = serverClient.GetStream();
		ushort lateTransactionId = await ScriptedServer.ReadRequest(stream);
		byte[] lateFrame = MakeFrame(lateTransactionId, lateResponseBody);
		await stream.WriteAsync(lateFrame.AsMemory(0, 8), TestContext.CancellationToken);
		await Assert.ThrowsExactlyAsync<TimeoutException>(() => readTask);

		readTask = server.ReadRegister(client);
		ushort transactionId = await ScriptedServer.ReadRequest(stream);
		await server.WriteSegments(stream, lateFrame[8..], MakeFrame(transactionId, responseBody));

		Assert.AreEqual((ushort)0x0505, await readTask);
	}

	#endregion Late responses

	#region Frame header

	/// <summary>
	/// Checks that a response with an invalid protocol ID or length closes the connection.
	/// </summary>
	[TestMethod]
	[DataRow(1, 5)]
	[DataRow(0, 1)]
	[DataRow(0, 255)]
	public async Task CloseConnectionAfterInvalidFrameHeader(int protocolId, int length)
	{
		using var client = server.CreateClient();
		var readTask = server.ReadRegister(client);
		using var serverClient = await server.Accept();
		var stream = serverClient.GetStream();
		ushort transactionId = await ScriptedServer.ReadRequest(stream);

		await stream.WriteAsync(
			MakeFrame(transactionId, protocolId, length, responseBody),
			TestContext.CancellationToken);

		await Assert.ThrowsExactlyAsync<ModbusException>(() => readTask);
		await AssertClosed(stream);
	}

	/// <summary>
	/// Checks that the shortest and the longest valid frame lengths are accepted.
	/// </summary>
	[TestMethod]
	[DataRow(2)]
	[DataRow(254)]
	public async Task AcceptFrameLengthLimits(int bodyLength)
	{
		byte[] body = [.. Enumerable.Range(0, bodyLength).Select(i => (byte)i)];
		var connection = await server.Connect();
		try
		{
			using var serverClient = await server.Accept();
			var stream = serverClient.GetStream();
			var responseTask = SendRequest(connection, NetworkTimeout);
			ushort transactionId = await ScriptedServer.ReadRequest(stream);

			await stream.WriteAsync(MakeFrame(transactionId, body), TestContext.CancellationToken);

			CollectionAssert.AreEqual(body, await responseTask);
		}
		finally
		{
			connection.Close();
		}
	}

	#endregion Frame header

	#region Helper methods

	/// <summary>
	/// Sends the request to read input register 5 over the connection and returns the response
	/// body.
	/// </summary>
	private async Task<byte[]> SendRequest(ModbusTcpConnection connection, TimeSpan timeout)
	{
		using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
		cts.CancelAfter(timeout);
		var response = await connection.SendRequest(requestBody, cts.Token);
		return response.ToArray();
	}

	/// <summary>
	/// Reads input register 5 with a new client and returns the transaction ID of the request.
	/// </summary>
	private async Task<ushort> ReadWithNewClient()
	{
		using var client = server.CreateClient();
		var readTask = server.ReadRegister(client);
		using var serverClient = await server.Accept();
		var stream = serverClient.GetStream();
		ushort transactionId = await ScriptedServer.ReadRequest(stream);
		await stream.WriteAsync(
			MakeFrame(transactionId, responseBody),
			TestContext.CancellationToken);
		await readTask;
		return transactionId;
	}

	#endregion Helper methods

	#region Properties

	/// <summary>
	/// Gets or sets the context of the current test.
	/// </summary>
	public TestContext TestContext { get; set; }

	#endregion Properties
}
