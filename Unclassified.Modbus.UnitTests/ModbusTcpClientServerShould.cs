namespace Unclassified.Modbus.UnitTests;

/// <summary>
/// Shows how a <see cref="ModbusClient"/> and a <see cref="ModbusTcpListener"/> work together
/// over the loopback interface.
/// </summary>
[TestClass]
public class ModbusTcpClientServerShould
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

	#region Client and server

	/// <summary>
	/// Checks that typed register values written by the client are read back unchanged.
	/// </summary>
	[TestMethod]
	public async Task RoundTripHoldingRegisters()
	{
		using var client = CreateClient();
		var objects = new ModbusCollection(ModbusObjectType.HoldingRegister);
		objects.SetUInt32(100, 0x12345678);
		objects.SetString8(102, "ABCDE");
		objects.SetDouble(105, -1234.5678);

		await client.Write(1, objects, TestContext.CancellationToken);
		var range = new ModbusRange(100, 108);
		var result = await client.Read(ModbusObjectType.HoldingRegister, 1, range, TestContext.CancellationToken);

		Assert.AreEqual(0x12345678u, result.GetUInt32(100));
		Assert.AreEqual("ABCDE", result.GetString8(102, 5));
		Assert.AreEqual(-1234.5678, result.GetDouble(105));
		Assert.AreEqual((ushort)0x1234, handler.HoldingRegisters[100]);
	}

	/// <summary>
	/// Checks that coil states written by the client are read back unchanged.
	/// </summary>
	[TestMethod]
	public async Task RoundTripCoils()
	{
		using var client = CreateClient();
		var objects = new ModbusCollection(ModbusObjectType.Coil);
		for (int address = 10; address < 30; address++)
		{
			objects.SetState(address, address % 3 == 0);
		}

		await client.Write(1, objects, TestContext.CancellationToken);
		var result = await client.Read(
			ModbusObjectType.Coil, 1, new ModbusRange(10, 29), TestContext.CancellationToken);

		for (int address = 10; address < 30; address++)
		{
			Assert.AreEqual(address % 3 == 0, result.GetState(address), $"Coil {address}");
		}
	}

	/// <summary>
	/// Checks that a read range beyond the protocol limit is split into requests the server
	/// accepts.
	/// </summary>
	[TestMethod]
	public async Task SplitLargeReadRange()
	{
		using var client = CreateClient();
		MemoryRequestHandler.FillWithAddresses(handler.InputRegisters, new(0, 299));
		var range = new ModbusRange(0, 299);

		var registers = await client.Read(ModbusObjectType.InputRegister, 1, range, TestContext.CancellationToken);

		Assert.AreEqual(300, registers.Count);
		Assert.AreEqual((ushort)299, registers.GetUInt16(299));
	}

	/// <summary>
	/// Checks that a write range beyond the protocol limit is split into requests the server
	/// accepts.
	/// </summary>
	[TestMethod]
	public async Task SplitLargeWriteRange()
	{
		using var client = CreateClient();
		var coils = new ModbusCollection(ModbusObjectType.Coil);
		for (int address = 0; address < 2100; address++)
		{
			coils.SetState(address, address % 5 == 0);
		}

		await client.Write(1, coils, TestContext.CancellationToken);

		CollectionAssert.AreEqual(
			new[] { new ModbusRange(0, 1967), new ModbusRange(1968, 2099) },
			handler.WrittenRanges);
	}

	/// <summary>
	/// Checks that the device ID is passed to the handler.
	/// </summary>
	[TestMethod]
	public async Task PassDeviceIdToHandler()
	{
		using var client = CreateClient();
		handler.HoldingRegisters[0] = 1;

		await client.Read(ModbusObjectType.HoldingRegister, 17, new ModbusRange(0), TestContext.CancellationToken);

		Assert.AreEqual((byte)17, handler.LastDeviceId);
	}

	#endregion Client and server

	#region Helper methods

	/// <summary>
	/// Creates a client that connects to the listener and does not retry.
	/// </summary>
	private ModbusClient CreateClient()
	{
		int port = listener.LocalEndPoint!.Port;
		var connectionFactory = new ModbusTcpConnectionFactory("::1", port, false);
		return new ModbusClient(connectionFactory, null) { RetryCount = 0 };
	}

	#endregion Helper methods

	#region Properties

	/// <summary>
	/// Gets or sets the context of the current test.
	/// </summary>
	public TestContext TestContext { get; set; }

	#endregion Properties
}
