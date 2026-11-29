using static Unclassified.Modbus.UnitTests.TestSupport.TcpHelper;

namespace Unclassified.Modbus.UnitTests;

/// <summary>
/// Shows how <see cref="ModbusTcpConnection"/> reports responses that do not match the request,
/// tested through a <see cref="ModbusClient"/> with a scripted server over the loopback interface.
/// </summary>
[TestClass]
public class ModbusTcpConnectionShouldFailTo
{
	#region Private data

	/// <summary>
	/// The response timeout of the client for tests that let a request time out.
	/// </summary>
	private static readonly TimeSpan shortResponseTimeout = TimeSpan.FromMilliseconds(500);

	/// <summary>
	/// The response body to reading input register 5 that the tests expect.
	/// </summary>
	private static readonly byte[] responseBody = [1, 4, 2, 0x05, 0x05];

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
	/// Checks that only responses with another transaction ID lead to a transaction ID mismatch
	/// error instead of a timeout, without switching the write mode.
	/// </summary>
	[TestMethod]
	public async Task WriteWithOnlyOtherTransactionIds()
	{
		using var client = server.CreateClient(responseTimeout: shortResponseTimeout, retryCount: 1);
		var objects = new ModbusCollection(ModbusObjectType.HoldingRegister);
		objects.SetUInt16(7, 0x1234);
		var writeTask = client.Write(1, objects, TestContext.CancellationToken);
		using var serverClient = await server.Accept();
		var stream = serverClient.GetStream();

		for (int i = 0; i < 2; i++)
		{
			ushort transactionId = await ScriptedServer.ReadRequest(stream);
			await stream.WriteAsync(
				MakeFrame(unchecked((ushort)(transactionId - 1)), [1, 6, 0, 7, 0x12, 0x34]),
				TestContext.CancellationToken);
		}

		var ex = await Assert.ThrowsExactlyAsync<ModbusException>(() => writeTask);
		Assert.AreEqual(ModbusError.TransactionIdMismatch, ex.Code);
		Assert.IsFalse(client.AlwaysWriteMultiple);
	}

	#endregion Transaction IDs

	#region Frame header

	/// <summary>
	/// Checks that a response with an invalid protocol ID or length is rejected.
	/// </summary>
	[TestMethod]
	[DataRow(1, 5)]
	[DataRow(0, 1)]
	[DataRow(0, 255)]
	public async Task ReadWithInvalidFrameHeader(int protocolId, int length)
	{
		using var client = server.CreateClient();
		var readTask = server.ReadRegister(client);
		using var serverClient = await server.Accept();
		var stream = serverClient.GetStream();
		ushort transactionId = await ScriptedServer.ReadRequest(stream);

		await stream.WriteAsync(
			MakeFrame(transactionId, protocolId, length, responseBody),
			TestContext.CancellationToken);

		var ex = await Assert.ThrowsExactlyAsync<ModbusException>(() => readTask);
		Assert.AreEqual(ModbusError.InvalidFrameHeader, ex.Code);
	}

	#endregion Frame header

	#region Properties

	/// <summary>
	/// Gets or sets the context of the current test.
	/// </summary>
	public TestContext TestContext { get; set; }

	#endregion Properties
}
