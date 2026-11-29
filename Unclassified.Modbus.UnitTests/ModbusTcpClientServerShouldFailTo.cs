namespace Unclassified.Modbus.UnitTests;

/// <summary>
/// Shows how a <see cref="ModbusClient"/> reports the exception responses of a
/// <see cref="ModbusTcpListener"/> over the loopback interface.
/// </summary>
[TestClass]
public class ModbusTcpClientServerShouldFailTo
{
	#region Private data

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
		listener = await TcpHelper.StartListener(new MemoryRequestHandler());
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

	#region Client and server

	/// <summary>
	/// Checks that an exception response of the server is thrown by the client.
	/// </summary>
	[TestMethod]
	public async Task ReadAddressNotProvidedByServer()
	{
		int port = listener.LocalEndPoint!.Port;
		var connectionFactory = new ModbusTcpConnectionFactory("::1", port, false);
		using var client = new ModbusClient(connectionFactory, null) { RetryCount = 0 };

		var ex = await Assert.ThrowsExactlyAsync<ModbusException>(
			() => client.Read(ModbusObjectType.HoldingRegister, 1, new ModbusRange(0), TestContext.CancellationToken));

		Assert.AreEqual(ModbusError.IllegalDataAddress, ex.Code);
	}

	#endregion Client and server

	#region Properties

	/// <summary>
	/// Gets or sets the context of the current test.
	/// </summary>
	public TestContext TestContext { get; set; }

	#endregion Properties
}
