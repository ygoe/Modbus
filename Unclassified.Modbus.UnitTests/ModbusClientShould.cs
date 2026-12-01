using System.Diagnostics;
using static Unclassified.Modbus.UnitTests.TestSupport.ClientHelper;

namespace Unclassified.Modbus.UnitTests;

/// <summary>
/// Shows how <see cref="ModbusClient"/> encodes requests and decodes responses with a fake
/// connection.
/// </summary>
[TestClass]
public class ModbusClientShould
{
	#region Read

	/// <summary>
	/// Checks the request and the decoding of register values.
	/// </summary>
	[TestMethod]
	public async Task ReadHoldingRegisters()
	{
		var connection = new FakeConnection(_ => [1, 3, 4, 0x12, 0x34, 0xab, 0xcd]);
		using var client = CreateClient(connection);

		var range = new ModbusRange(0x0102, 0x0103);

		var objects = await client.Read(ModbusObjectType.HoldingRegister, 1, range, TestContext.CancellationToken);

		byte[] expectedRequest = [1, 3, 0x01, 0x02, 0x00, 0x02];
		CollectionAssert.AreEqual(expectedRequest, connection.Requests.Single());
		Assert.AreEqual((ushort)0x1234, objects.GetUInt16(0x0102));
		Assert.AreEqual((ushort)0xabcd, objects.GetUInt16(0x0103));
	}

	/// <summary>
	/// Checks the decoding of coil states in address order from the least significant bit.
	/// </summary>
	[TestMethod]
	public async Task ReadCoilsLeastSignificantBitFirst()
	{
		var connection = new FakeConnection(_ => [1, 1, 2, 0x05, 0x02]);
		using var client = CreateClient(connection);

		var objects = await client.Read(ModbusObjectType.Coil, 1, new ModbusRange(0, 9), TestContext.CancellationToken);

		byte[] expectedRequest = [1, 1, 0x00, 0x00, 0x00, 10];
		CollectionAssert.AreEqual(expectedRequest, connection.Requests.Single());
		Assert.AreEqual(10, objects.Count);
		bool[] states = [.. Enumerable.Range(0, 10).Select(objects.GetState)];
		CollectionAssert.AreEqual(
			new[] { true, false, true, false, false, false, false, false, false, true },
			states);
	}

	/// <summary>
	/// Checks that a range longer than the protocol limit is read with multiple requests.
	/// </summary>
	[TestMethod]
	public async Task SplitLongReadRangeAtProtocolLimit()
	{
		var connection = new FakeConnection(request => MakeRegisterReadResponse(request));
		using var client = CreateClient(connection);

		var objects = await client.Read(
			ModbusObjectType.InputRegister, 1, new ModbusRange(0, 199), TestContext.CancellationToken);

		CollectionAssert.AreEqual(new[] { (0, 125), (125, 75) }, GetStartAndCounts(connection));
		Assert.AreEqual(200, objects.Count);
		Assert.AreEqual((ushort)150, objects.GetUInt16(150));
	}

	/// <summary>
	/// Checks that the configured maximum request length is used if it is below the limit.
	/// </summary>
	[TestMethod]
	public async Task LimitReadRequestsToMaxRequestLength()
	{
		var connection = new FakeConnection(request => MakeRegisterReadResponse(request));
		using var client = CreateClient(connection, maxRequestLength: 10);

		await client.Read(ModbusObjectType.HoldingRegister, 1, new ModbusRange(0, 24), TestContext.CancellationToken);

		CollectionAssert.AreEqual(
			new[] { (0, 10), (10, 10), (20, 5) },
			GetStartAndCounts(connection));
	}

	/// <summary>
	/// Checks that ranges are read in one request if the gap is within the allowed waste.
	/// </summary>
	[TestMethod]
	public async Task ReadGapWithinAllowedWasteInSingleRequest()
	{
		var connection = new FakeConnection(request => MakeRegisterReadResponse(request));
		using var client = CreateClient(connection, allowedRequestWaste: 5);

		ModbusRange[] ranges = [new(0, 1), new(5, 6)];

		await client.Read(ModbusObjectType.HoldingRegister, 1, ranges, TestContext.CancellationToken);

		CollectionAssert.AreEqual(new[] { (0, 7) }, GetStartAndCounts(connection));
	}

	/// <summary>
	/// Checks that the remaining registers are requested if a device returns fewer than
	/// requested.
	/// </summary>
	[TestMethod]
	public async Task RequestRemainderAfterShorterResponse()
	{
		var connection = new FakeConnection(
			request => MakeRegisterReadResponse(request, maxCount: 4));
		using var client = CreateClient(connection);

		var objects = await client.Read(
			ModbusObjectType.HoldingRegister, 1, new ModbusRange(0, 9), TestContext.CancellationToken);

		CollectionAssert.AreEqual(new[] { (0, 10), (4, 6), (8, 2) }, GetStartAndCounts(connection));
		Assert.AreEqual(10, objects.Count);
		Assert.AreEqual((ushort)9, objects.GetUInt16(9));
	}

	/// <summary>
	/// Checks that a request is repeated after a busy response.
	/// </summary>
	[TestMethod]
	public async Task RetryAfterBusyResponse()
	{
		int requestCount = 0;
		var connection = new FakeConnection(request =>
			++requestCount == 1 ?
				[1, 0x83, (byte)ModbusError.ServerDeviceBusy] :
				MakeRegisterReadResponse(request));
		using var client = CreateClient(connection, retryCount: 1);

		var objects = await client.Read(
			ModbusObjectType.HoldingRegister, 1, new ModbusRange(0, 1), TestContext.CancellationToken);

		Assert.HasCount(2, connection.Requests);
		Assert.AreEqual(2, objects.Count);
	}

	/// <summary>
	/// Checks that the connection is closed after a CRC error that suggests it is out of sync.
	/// </summary>
	[TestMethod]
	public async Task CloseConnectionAfterCrcError()
	{
		var connection = new FakeConnection(
			_ => throw new ModbusException(ModbusError.CrcMismatch));
		using var client = CreateClient(connection);

		await Assert.ThrowsExactlyAsync<ModbusException>(
			() => client.Read(ModbusObjectType.HoldingRegister, 1, new ModbusRange(0), TestContext.CancellationToken));

		Assert.IsFalse(connection.IsOpen);
	}

	/// <summary>
	/// Checks that the connection is closed after each request without an idle timeout.
	/// </summary>
	[TestMethod]
	public async Task CloseConnectionAfterEachRequestWithoutIdleTimeout()
	{
		var connection = new FakeConnection(request => MakeRegisterReadResponse(request));
		using var client = CreateClient(connection, idleTimeout: TimeSpan.Zero);

		await client.Read(ModbusObjectType.HoldingRegister, 1, new ModbusRange(0), TestContext.CancellationToken);
		await client.Read(ModbusObjectType.HoldingRegister, 1, new ModbusRange(0), TestContext.CancellationToken);

		Assert.AreEqual(2, connection.OpenCount);
		Assert.IsFalse(connection.IsOpen);
	}

	/// <summary>
	/// Checks that the connection is kept open across requests with an infinite idle timeout.
	/// </summary>
	[TestMethod]
	public async Task KeepConnectionOpenWithInfiniteIdleTimeout()
	{
		var connection = new FakeConnection(request => MakeRegisterReadResponse(request));
		using var client = CreateClient(connection, idleTimeout: Timeout.InfiniteTimeSpan);

		await client.Read(ModbusObjectType.HoldingRegister, 1, new ModbusRange(0), TestContext.CancellationToken);
		await client.Read(ModbusObjectType.HoldingRegister, 1, new ModbusRange(0), TestContext.CancellationToken);

		Assert.AreEqual(1, connection.OpenCount);
		Assert.IsTrue(connection.IsOpen);
	}

	/// <summary>
	/// Checks that the connection is closed after the idle timeout.
	/// </summary>
	[TestMethod]
	public async Task CloseConnectionAfterIdleTimeout()
	{
		var connection = new FakeConnection(request => MakeRegisterReadResponse(request));
		using var client = CreateClient(connection, idleTimeout: TimeSpan.FromMilliseconds(50));

		await client.Read(ModbusObjectType.HoldingRegister, 1, new ModbusRange(0), TestContext.CancellationToken);
		using var cts = new CancellationTokenSource(TcpHelper.NetworkTimeout);
		while (connection.IsOpen)
		{
			await Task.Delay(10, cts.Token);
		}

		Assert.AreEqual(1, connection.OpenCount);
	}

	/// <summary>
	/// Checks that the limit of the protocol applies if the maximum request length is larger.
	/// </summary>
	[TestMethod]
	public async Task LimitReadRequestsToProtocolLimitBelowMaxRequestLength()
	{
		var connection = new FakeConnection(request => MakeRegisterReadResponse(request));
		using var client = CreateClient(connection, maxRequestLength: 200);

		await client.Read(ModbusObjectType.HoldingRegister, 1, new ModbusRange(0, 199), TestContext.CancellationToken);

		CollectionAssert.AreEqual(new[] { (0, 125), (125, 75) }, GetStartAndCounts(connection));
	}

	/// <summary>
	/// Checks that a request is repeated after a timeout.
	/// </summary>
	[TestMethod]
	public async Task RetryAfterTimeout()
	{
		var connection = new FakeConnection(request => MakeRegisterReadResponse(request));
		connection.IsUnanswered = _ => connection.Requests.Count == 1;
		using var client = CreateClient(
			connection, retryCount: 1, responseTimeout: TimeSpan.FromMilliseconds(100));

		var objects = await client.Read(
			ModbusObjectType.HoldingRegister, 1, new ModbusRange(7), TestContext.CancellationToken);

		Assert.HasCount(2, connection.Requests);
		Assert.AreEqual((ushort)7, objects.GetUInt16(7));
	}

	/// <summary>
	/// Checks that a cancelled request releases the connection for the next request.
	/// </summary>
	[TestMethod]
	public async Task ReadAfterCancelledRequest()
	{
		var connection = new FakeConnection(request => MakeRegisterReadResponse(request));
		connection.IsUnanswered = _ => connection.Requests.Count == 1;
		using var client = CreateClient(connection);
		using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
		// Base type only: the connection wait or retry delay may throw TaskCanceledException
		await Assert.ThrowsAsync<OperationCanceledException>(
			() => client.Read(ModbusObjectType.HoldingRegister, 1, new ModbusRange(0), cts.Token));

		var objects = await client.Read(
			ModbusObjectType.HoldingRegister, 1, new ModbusRange(7), TestContext.CancellationToken);

		Assert.AreEqual((ushort)7, objects.GetUInt16(7));
	}

	/// <summary>
	/// Checks that the request events contain the request and response data.
	/// </summary>
	[TestMethod]
	public async Task RaiseEventsForRead()
	{
		var connection = new FakeConnection(request => MakeRegisterReadResponse(request));
		using var client = CreateClient(connection);
		ModbusClient.RequestEventArgs? requestArgs = null;
		ModbusClient.ResponseEventArgs? responseArgs = null;
		client.SendingRequest += (sender, args) => requestArgs = args;
		client.ResponseReceived += (sender, args) => responseArgs = args;

		await client.Read(ModbusObjectType.HoldingRegister, 5, new ModbusRange(10, 11), TestContext.CancellationToken);

		Assert.IsNotNull(requestArgs);
		Assert.AreEqual((byte)5, requestArgs.DeviceId);
		Assert.AreEqual("ReadHoldingRegisters", requestArgs.FunctionCode);
		Assert.AreEqual((ushort)10, requestArgs.StartAddress);
		Assert.AreEqual((ushort)2, requestArgs.Count);
		Assert.IsNotNull(responseArgs);
		Assert.AreEqual((byte)5, responseArgs.DeviceId);
		CollectionAssert.AreEqual(new ushort[] { 10, 11 }, responseArgs.DataArray);
	}

	/// <summary>
	/// Checks that the response event contains one state value for each read coil.
	/// </summary>
	[TestMethod]
	public async Task RaiseEventWithStatesForReadCoils()
	{
		var connection = new FakeConnection(_ => [1, 1, 2, 0x05, 0x02]);
		using var client = CreateClient(connection);
		ModbusClient.ResponseEventArgs? responseArgs = null;
		client.ResponseReceived += (sender, args) => responseArgs = args;

		await client.Read(ModbusObjectType.Coil, 1, new ModbusRange(0, 9), TestContext.CancellationToken);

		Assert.IsNotNull(responseArgs);
		CollectionAssert.AreEqual(
			new ushort[] { 1, 0, 1, 0, 0, 0, 0, 0, 0, 1 },
			responseArgs.DataArray);
	}

	/// <summary>
	/// Checks that a read that is started while another one waits for its response does not change
	/// the event data of the other read.
	/// </summary>
	[TestMethod]
	public async Task RaiseEventsWithOwnDataForOverlappingReads()
	{
		var connection = new FakeConnection(request => MakeRegisterReadResponse(request));
		using var client = CreateClient(connection);
		var requestArgs = new List<ModbusClient.RequestEventArgs>();
		var responseArgs = new List<ModbusClient.ResponseEventArgs>();
		Task<ModbusCollection>? otherRead = null;
		client.SendingRequest += (sender, args) =>
		{
			requestArgs.Add(args);
			// Start the other read while the first one holds the connection
			otherRead ??= client.Read(
				ModbusObjectType.HoldingRegister,
				2,
				new ModbusRange(10),
				TestContext.CancellationToken);
		};
		client.ResponseReceived += (sender, args) => responseArgs.Add(args);

		await client.Read(
			ModbusObjectType.HoldingRegister, 1, new ModbusRange(0, 1), TestContext.CancellationToken);
		Assert.IsNotNull(otherRead);
		await otherRead;

		Assert.HasCount(2, requestArgs);
		Assert.AreEqual((byte)1, requestArgs[0].DeviceId);
		Assert.AreEqual((ushort)0, requestArgs[0].StartAddress);
		Assert.AreEqual((byte)2, requestArgs[1].DeviceId);
		Assert.AreEqual((ushort)10, requestArgs[1].StartAddress);
		Assert.HasCount(2, responseArgs);
		Assert.AreEqual((byte)1, responseArgs[0].DeviceId);
		CollectionAssert.AreEqual(new ushort[] { 0, 1 }, responseArgs[0].DataArray);
		Assert.AreEqual((byte)2, responseArgs[1].DeviceId);
		CollectionAssert.AreEqual(new ushort[] { 10 }, responseArgs[1].DataArray);
	}

	#endregion Read

	#region Write

	/// <summary>
	/// Checks the request to write a single register.
	/// </summary>
	[TestMethod]
	public async Task WriteSingleRegister()
	{
		var connection = new FakeConnection(request => request);
		using var client = CreateClient(connection);
		var objects = new ModbusCollection(ModbusObjectType.HoldingRegister);
		objects.SetUInt16(0x10, 0xbeef);

		await client.Write(1, objects, TestContext.CancellationToken);

		byte[] expectedRequest = [1, 6, 0x00, 0x10, 0xbe, 0xef];
		CollectionAssert.AreEqual(expectedRequest, connection.Requests.Single());
	}

	/// <summary>
	/// Checks the request to write a single coil.
	/// </summary>
	[TestMethod]
	public async Task WriteSingleCoil()
	{
		var connection = new FakeConnection(request => request);
		using var client = CreateClient(connection);
		var objects = new ModbusCollection(ModbusObjectType.Coil);
		objects.SetState(3, true);

		await client.Write(1, objects, TestContext.CancellationToken);

		byte[] expectedRequest = [1, 5, 0x00, 0x03, 0xff, 0x00];
		CollectionAssert.AreEqual(expectedRequest, connection.Requests.Single());
	}

	/// <summary>
	/// Checks the request to switch a single coil off.
	/// </summary>
	[TestMethod]
	public async Task WriteSingleCoilOff()
	{
		var connection = new FakeConnection(request => request);
		using var client = CreateClient(connection);
		var objects = new ModbusCollection(ModbusObjectType.Coil);
		objects.SetState(3, false);

		await client.Write(1, objects, TestContext.CancellationToken);

		byte[] expectedRequest = [1, 5, 0x00, 0x03, 0x00, 0x00];
		CollectionAssert.AreEqual(expectedRequest, connection.Requests.Single());
	}

	/// <summary>
	/// Checks that a write is repeated after a busy response.
	/// </summary>
	[TestMethod]
	public async Task RetryWriteAfterBusyResponse()
	{
		int requestCount = 0;
		var connection = new FakeConnection(request =>
			++requestCount == 1 ? [1, 0x86, (byte)ModbusError.ServerDeviceBusy] : request);
		using var client = CreateClient(connection, retryCount: 1);
		var objects = new ModbusCollection(ModbusObjectType.HoldingRegister);
		objects.SetUInt16(0x10, 0xbeef);

		await client.Write(1, objects, TestContext.CancellationToken);

		Assert.HasCount(2, connection.Requests);
		CollectionAssert.AreEqual(connection.Requests[0], connection.Requests[1]);
	}

	/// <summary>
	/// Checks the request to write multiple registers.
	/// </summary>
	[TestMethod]
	public async Task WriteMultipleRegisters()
	{
		var connection = new FakeConnection(request => request[..6]);
		using var client = CreateClient(connection);
		var objects = new ModbusCollection(ModbusObjectType.HoldingRegister);
		objects.SetUInt32(0x20, 0x12345678);

		await client.Write(1, objects, TestContext.CancellationToken);

		CollectionAssert.AreEqual(
			new byte[] { 1, 16, 0x00, 0x20, 0x00, 0x02, 4, 0x12, 0x34, 0x56, 0x78 },
			connection.Requests.Single());
	}

	/// <summary>
	/// Checks the request to write multiple coils in address order from the least significant
	/// bit.
	/// </summary>
	[TestMethod]
	public async Task WriteMultipleCoilsLeastSignificantBitFirst()
	{
		var connection = new FakeConnection(request => request[..6]);
		using var client = CreateClient(connection);
		var objects = new ModbusCollection(ModbusObjectType.Coil);
		for (int address = 0; address < 10; address++)
		{
			objects.SetState(address, address is 0 or 2 or 9);
		}

		await client.Write(1, objects, TestContext.CancellationToken);

		CollectionAssert.AreEqual(
			new byte[] { 1, 15, 0x00, 0x00, 0x00, 10, 2, 0x05, 0x02 },
			connection.Requests.Single());
	}

	/// <summary>
	/// Checks that the request event contains one state value for each written coil.
	/// </summary>
	[TestMethod]
	public async Task RaiseEventWithStatesForWrittenCoils()
	{
		var connection = new FakeConnection(request => request[..6]);
		using var client = CreateClient(connection);
		ModbusClient.RequestEventArgs? requestArgs = null;
		client.SendingRequest += (sender, args) => requestArgs = args;
		var objects = new ModbusCollection(ModbusObjectType.Coil);
		for (int address = 0; address < 10; address++)
		{
			objects.SetState(address, address is 0 or 2 or 9);
		}

		await client.Write(1, objects, TestContext.CancellationToken);

		Assert.IsNotNull(requestArgs);
		CollectionAssert.AreEqual(
			new ushort[] { 1, 0, 1, 0, 0, 0, 0, 0, 0, 1 },
			requestArgs.DataArray);
	}

	/// <summary>
	/// Checks that each register is written individually if a device does not respond to the
	/// multiple write function, also with retries turned off.
	/// </summary>
	[TestMethod]
	[DataRow(0)]
	[DataRow(1)]
	public async Task WriteEachRegisterAfterMultipleWriteTimesOut(int retryCount)
	{
		var connection = new FakeConnection(request => request)
		{
			IsUnanswered = request => request[1] == 16
		};
		using var client = CreateClient(
			connection, retryCount: retryCount, responseTimeout: TimeSpan.FromMilliseconds(100));
		var objects = new ModbusCollection(ModbusObjectType.HoldingRegister);
		objects.SetUInt16(0x10, 0x1111);
		objects.SetUInt16(0x11, 0x2222);

		await client.Write(1, objects, TestContext.CancellationToken);

		byte[] functionCodes = [.. connection.Requests.Select(r => r[1])];
		CollectionAssert.AreEqual(new byte[] { 16, 6, 6 }, functionCodes);
		Assert.IsTrue(client.AlwaysWriteSingle);
	}

	/// <summary>
	/// Checks that the multiple write function is used if a device does not respond to the single
	/// write function, also with retries turned off.
	/// </summary>
	[TestMethod]
	[DataRow(0)]
	[DataRow(1)]
	public async Task SwitchToMultipleWriteAfterSingleWriteTimesOut(int retryCount)
	{
		var connection = new FakeConnection(request => request[..6])
		{
			IsUnanswered = request => request[1] == 6
		};
		using var client = CreateClient(
			connection, retryCount: retryCount, responseTimeout: TimeSpan.FromMilliseconds(100));
		var objects = new ModbusCollection(ModbusObjectType.HoldingRegister);
		objects.SetUInt16(0x10, 0xbeef);

		await client.Write(1, objects, TestContext.CancellationToken);

		byte[] functionCodes = [.. connection.Requests.Select(r => r[1])];
		CollectionAssert.AreEqual(new byte[] { 6, 16 }, functionCodes);
		Assert.IsTrue(client.AlwaysWriteMultiple);
	}

	/// <summary>
	/// Checks that a range longer than the protocol limit is written with multiple requests.
	/// </summary>
	[TestMethod]
	public async Task SplitLongWriteRangeAtProtocolLimit()
	{
		var connection = new FakeConnection(request => request[..6]);
		using var client = CreateClient(connection);
		var objects = new ModbusCollection(ModbusObjectType.HoldingRegister);
		for (int address = 0; address < 130; address++)
		{
			objects.SetUInt16(address, (ushort)address);
		}

		await client.Write(1, objects, TestContext.CancellationToken);

		CollectionAssert.AreEqual(new[] { (0, 123), (123, 7) }, GetStartAndCounts(connection));
	}

	/// <summary>
	/// Checks that the multiple write function is used if a device rejects the single write
	/// function.
	/// </summary>
	[TestMethod]
	public async Task SwitchToMultipleWriteAfterSingleWriteRejected()
	{
		var connection = new FakeConnection(request =>
			request[1] == 6 ? [1, 0x86, (byte)ModbusError.IllegalFunction] : request[..6]);
		using var client = CreateClient(connection);
		var objects = new ModbusCollection(ModbusObjectType.HoldingRegister);
		objects.SetUInt16(0x10, 0xbeef);

		await client.Write(1, objects, TestContext.CancellationToken);

		byte[] functionCodes = [.. connection.Requests.Select(r => r[1])];
		CollectionAssert.AreEqual(new byte[] { 6, 16 }, functionCodes);
		Assert.IsTrue(client.AlwaysWriteMultiple);
	}

	/// <summary>
	/// Checks that each register is written individually if a device rejects the multiple write
	/// function.
	/// </summary>
	[TestMethod]
	public async Task WriteEachRegisterAfterMultipleWriteRejected()
	{
		var connection = new FakeConnection(request =>
			request[1] == 16 ? [1, 0x90, (byte)ModbusError.IllegalFunction] : request);
		using var client = CreateClient(connection);
		var objects = new ModbusCollection(ModbusObjectType.HoldingRegister);
		objects.SetUInt16(0x10, 0x1111);
		objects.SetUInt16(0x11, 0x2222);
		objects.SetUInt16(0x12, 0x3333);

		await client.Write(1, objects, TestContext.CancellationToken);

		byte[][] expectedSingleRequests =
		[
			[1, 6, 0x00, 0x10, 0x11, 0x11],
			[1, 6, 0x00, 0x11, 0x22, 0x22],
			[1, 6, 0x00, 0x12, 0x33, 0x33]
		];
		Assert.IsTrue(client.AlwaysWriteSingle);
		Assert.HasCount(4, connection.Requests);
		Assert.AreEqual((byte)16, connection.Requests[0][1]);
		for (int i = 0; i < expectedSingleRequests.Length; i++)
		{
			CollectionAssert.AreEqual(expectedSingleRequests[i], connection.Requests[i + 1]);
		}
	}

	/// <summary>
	/// Checks that the remaining registers are written if a device confirms fewer than
	/// requested.
	/// </summary>
	[TestMethod]
	public async Task WriteRemainderAfterFewerConfirmed()
	{
		var connection = new FakeConnection(request =>
		{
			// Confirm at most 2 registers
			byte[] response = request[..6];
			response[4] = 0;
			response[5] = Math.Min(request[5], (byte)2);
			return response;
		});
		using var client = CreateClient(connection);
		var objects = new ModbusCollection(ModbusObjectType.HoldingRegister);
		objects.SetUInt32(0x10, 0x11112222);
		objects.SetUInt32(0x12, 0x33334444);

		await client.Write(1, objects, TestContext.CancellationToken);

		CollectionAssert.AreEqual(new[] { (0x10, 4), (0x12, 2) }, GetStartAndCounts(connection));
		byte[] expectedRequest = [1, 16, 0x00, 0x12, 0x00, 0x02, 4, 0x33, 0x33, 0x44, 0x44];
		CollectionAssert.AreEqual(expectedRequest, connection.Requests[1]);
	}

	/// <summary>
	/// Checks that a write after the switch to single write mode does not try the multiple write
	/// function again.
	/// </summary>
	[TestMethod]
	public async Task KeepSingleWriteModeForNextWrite()
	{
		var connection = new FakeConnection(request =>
			request[1] == 16 ? [1, 0x90, (byte)ModbusError.IllegalFunction] : request);
		using var client = CreateClient(connection);
		var objects = new ModbusCollection(ModbusObjectType.HoldingRegister);
		objects.SetUInt32(0x10, 0x11112222);
		await client.Write(1, objects, TestContext.CancellationToken);
		connection.Requests.Clear();

		await client.Write(1, objects, TestContext.CancellationToken);

		byte[] functionCodes = [.. connection.Requests.Select(r => r[1])];
		CollectionAssert.AreEqual(new byte[] { 6, 6 }, functionCodes);
	}

	#endregion Write

	#region Read device identification

	/// <summary>
	/// Checks the request and the decoding of the basic device identification objects.
	/// </summary>
	[TestMethod]
	public async Task ReadBasicDeviceIdentification()
	{
		byte[] response =
		[
			1, 43, 14, 1,
			0x01,   // Conformity level: basic identification, stream access only
			0x00,   // More follows: no
			0x00,   // Next object ID
			3,   // Number of objects
			0x00, 3, (byte)'A', (byte)'B', (byte)'C',
			0x01, 2, (byte)'P', (byte)'1',
			0x02, 3, (byte)'1', (byte)'.', (byte)'0'
		];
		var connection = new FakeConnection(_ => response);
		using var client = CreateClient(connection);

		var values = await client.ReadDeviceIdentification(1, TestContext.CancellationToken);

		CollectionAssert.AreEqual(new byte[] { 1, 43, 14, 1, 0 }, connection.Requests.Single());
		Assert.AreEqual("ABC", values[ModbusDeviceIdentificationObject.VendorName]);
		Assert.AreEqual("P1", values[ModbusDeviceIdentificationObject.ProductCode]);
		Assert.AreEqual("1.0", values[ModbusDeviceIdentificationObject.MajorMinorRevision]);
	}

	/// <summary>
	/// Checks that the regular category is read from its first object if a device rejects
	/// starting at object 0.
	/// </summary>
	[TestMethod]
	public async Task ReadRegularDeviceIdentificationFromFirstObjectWhenZeroRejected()
	{
		byte[] basicResponse =
		[
			1, 43, 14, 1,
			0x02,   // Conformity level: regular identification, stream access only
			0x00,   // More follows: no
			0x00,   // Next object ID
			1,   // Number of objects
			0x00, 1, (byte)'V'
		];
		byte[] regularResponse =
		[
			1, 43, 14, 2, 0x02, 0x00, 0x00,
			1,   // Number of objects
			0x03, 3, (byte)'u', (byte)'r', (byte)'l'
		];
		var connection = new FakeConnection(request => (request[3], request[4]) switch
		{
			(1, _) => basicResponse,
			(2, 0) => [1, 0xab, (byte)ModbusError.IllegalDataAddress],
			_ => regularResponse
		});
		using var client = CreateClient(connection);

		var values = await client.ReadDeviceIdentification(1, TestContext.CancellationToken);

		byte[] expectedLastRequest =
			[1, 43, 14, 2, (byte)ModbusDeviceIdentificationObject.VendorUrl];
		Assert.HasCount(3, connection.Requests);
		CollectionAssert.AreEqual(expectedLastRequest, connection.Requests[2]);
		Assert.AreEqual("V", values[ModbusDeviceIdentificationObject.VendorName]);
		Assert.AreEqual("url", values[ModbusDeviceIdentificationObject.VendorUrl]);
	}

	/// <summary>
	/// Checks that the extended category is read from the first private object if a device
	/// rejects starting at object 0.
	/// </summary>
	[TestMethod]
	public async Task ReadExtendedDeviceIdentificationFromFirstPrivateObjectWhenZeroRejected()
	{
		byte[] basicResponse =
		[
			1, 43, 14, 1,
			0x03,   // Conformity level: extended identification, stream access only
			0x00, 0x00, 1,
			0x00, 1, (byte)'V'
		];
		byte[] regularResponse = [1, 43, 14, 2, 0x03, 0x00, 0x00, 1, 0x03, 1, (byte)'u'];
		byte[] extendedResponse = [1, 43, 14, 3, 0x03, 0x00, 0x00, 1, 0x80, 1, (byte)'x'];
		var connection = new FakeConnection(request => (request[3], request[4]) switch
		{
			(1, _) => basicResponse,
			(2, _) => regularResponse,
			(3, 0) => [1, 0xab, (byte)ModbusError.IllegalDataAddress],
			_ => extendedResponse
		});
		using var client = CreateClient(connection);

		var values = await client.ReadDeviceIdentification(1, TestContext.CancellationToken);

		byte[] expectedLastRequest =
			[1, 43, 14, 3, (byte)ModbusDeviceIdentificationObject.FirstPrivateObject];
		CollectionAssert.AreEqual(expectedLastRequest, connection.Requests[^1]);
		Assert.AreEqual("x", values[ModbusDeviceIdentificationObject.FirstPrivateObject]);
	}

	/// <summary>
	/// Checks that the device identification is continued at the next object ID while the device
	/// indicates that more objects follow.
	/// </summary>
	[TestMethod]
	public async Task ContinueDeviceIdentificationAtNextObjectId()
	{
		byte[] firstResponse =
		[
			1, 43, 14, 1, 0x01,
			0xff,   // More follows: yes
			0x02,   // Next object ID
			2,
			0x00, 1, (byte)'A',
			0x01, 1, (byte)'B'
		];
		byte[] secondResponse = [1, 43, 14, 1, 0x01, 0x00, 0x00, 1, 0x02, 1, (byte)'C'];
		var connection = new FakeConnection(request => request[4] == 0 ? firstResponse : secondResponse);
		using var client = CreateClient(connection);

		var values = await client.ReadDeviceIdentification(1, TestContext.CancellationToken);

		Assert.HasCount(2, connection.Requests);
		CollectionAssert.AreEqual(new byte[] { 1, 43, 14, 1, 0x02 }, connection.Requests[1]);
		Assert.AreEqual("A", values[ModbusDeviceIdentificationObject.VendorName]);
		Assert.AreEqual("C", values[ModbusDeviceIdentificationObject.MajorMinorRevision]);
	}

	/// <summary>
	/// Checks that a device identification request is repeated after a busy response.
	/// </summary>
	[TestMethod]
	public async Task RetryDeviceIdentificationAfterBusyResponse()
	{
		int requestCount = 0;
		var connection = new FakeConnection(_ =>
			++requestCount == 1 ?
				[1, 0xab, (byte)ModbusError.ServerDeviceBusy] :
				[1, 43, 14, 1, 0x01, 0x00, 0x00, 1, 0x00, 1, (byte)'V']);
		using var client = CreateClient(connection, retryCount: 1);

		var values = await client.ReadDeviceIdentification(1, TestContext.CancellationToken);

		Assert.HasCount(2, connection.Requests);
		Assert.AreEqual("V", values[ModbusDeviceIdentificationObject.VendorName]);
	}

	#endregion Read device identification

	#region Response checks

	/// <summary>
	/// Checks that the connection is closed to get back in sync after a read response that does
	/// not belong to the request.
	/// </summary>
	/// <param name="response">The response body for reading holding registers 0 and 1 of device 1.</param>
	[TestMethod]
	[DataRow(new byte[] { 1, 4, 4, 0x00, 0x01, 0x00, 0x02 }, DisplayName = "Other function code")]
	[DataRow(new byte[] { 2, 3, 4, 0x00, 0x01, 0x00, 0x02 }, DisplayName = "Other device ID")]
	[DataRow(new byte[] { 1, 3, 4, 0x00 }, DisplayName = "Incomplete")]
	public async Task CloseConnectionAfterMismatchingReadResponse(byte[] response)
	{
		var connection = new FakeConnection(_ => response);
		using var client = CreateClient(connection);
		var range = new ModbusRange(0, 1);

		await Assert.ThrowsExactlyAsync<ModbusException>(
			() => client.Read(
				ModbusObjectType.HoldingRegister, 1, range, TestContext.CancellationToken));

		Assert.IsFalse(connection.IsOpen);
	}

	/// <summary>
	/// Checks that a write confirmation for another address finally closes the connection to get
	/// back in sync.
	/// </summary>
	[TestMethod]
	public async Task CloseConnectionAfterOtherAddressConfirmed()
	{
		var connection = new FakeConnection(_ => [1, 6, 0x00, 0x11, 0xbe, 0xef]);
		using var client = CreateClient(connection, retryCount: 1);
		var objects = new ModbusCollection(ModbusObjectType.HoldingRegister);
		objects.SetUInt16(0x10, 0xbeef);

		await Assert.ThrowsExactlyAsync<ModbusException>(
			() => client.Write(1, objects, TestContext.CancellationToken));

		Assert.IsFalse(connection.IsOpen);
	}

	/// <summary>
	/// Checks that the request is repeated after a response from another device.
	/// </summary>
	[TestMethod]
	public async Task RetryAfterResponseFromOtherDevice()
	{
		int requestCount = 0;
		var connection = new FakeConnection(_ =>
			++requestCount == 1 ? [2, 3, 2, 0x00, 0x02] : [1, 3, 2, 0x00, 0x01]);
		using var client = CreateClient(connection, retryCount: 1);
		var range = new ModbusRange(0);

		var objects = await client.Read(
			ModbusObjectType.HoldingRegister, 1, range, TestContext.CancellationToken);

		Assert.HasCount(2, connection.Requests);
		Assert.AreEqual((ushort)1, objects.GetUInt16(0));
	}

	/// <summary>
	/// Checks that a response from another device is accepted if the check is disabled.
	/// </summary>
	[TestMethod]
	public async Task AcceptResponseFromOtherDeviceWhenIgnored()
	{
		var connection = new FakeConnection(_ => [2, 3, 2, 0x00, 0x01]);
		using var client = CreateClient(connection, ignoreDeviceIdMismatch: true);
		var range = new ModbusRange(0);

		var objects = await client.Read(
			ModbusObjectType.HoldingRegister, 1, range, TestContext.CancellationToken);

		Assert.AreEqual((ushort)1, objects.GetUInt16(0));
	}

	/// <summary>
	/// Checks that registers beyond the requested range are ignored, also at the end of the
	/// address space.
	/// </summary>
	[TestMethod]
	public async Task IgnoreMoreRegistersThanRequested()
	{
		var connection = new FakeConnection(
			_ => [1, 3, 8, 0x00, 0x01, 0x00, 0x02, 0x00, 0x03, 0x00, 0x04]);
		using var client = CreateClient(connection);
		ModbusClient.ResponseEventArgs? responseArgs = null;
		client.ResponseReceived += (sender, args) => responseArgs = args;
		var range = new ModbusRange(65534, 65535);

		var objects = await client.Read(
			ModbusObjectType.HoldingRegister, 1, range, TestContext.CancellationToken);

		Assert.AreEqual(2, objects.Count);
		Assert.AreEqual((ushort)1, objects.GetUInt16(65534));
		Assert.AreEqual((ushort)2, objects.GetUInt16(65535));
		CollectionAssert.AreEqual(new ushort[] { 1, 2 }, responseArgs?.DataArray);
	}

	/// <summary>
	/// Checks that an incomplete register at the end of the data is ignored and requested
	/// again.
	/// </summary>
	[TestMethod]
	public async Task IgnoreIncompleteRegister()
	{
		int requestCount = 0;
		var connection = new FakeConnection(request =>
			++requestCount == 1 ?
				[1, 3, 3, 0x00, 0x05, 0xff] :
				MakeRegisterReadResponse(request));
		using var client = CreateClient(connection);
		var range = new ModbusRange(0, 1);

		var objects = await client.Read(
			ModbusObjectType.HoldingRegister, 1, range, TestContext.CancellationToken);

		CollectionAssert.AreEqual(new[] { (0, 2), (1, 1) }, GetStartAndCounts(connection));
		Assert.AreEqual((ushort)5, objects.GetUInt16(0));
		Assert.AreEqual((ushort)1, objects.GetUInt16(1));
	}

	/// <summary>
	/// Checks that coil data bytes beyond the requested coils are ignored.
	/// </summary>
	[TestMethod]
	public async Task IgnoreMoreCoilsThanRequested()
	{
		var connection = new FakeConnection(_ => [1, 1, 3, 0x05, 0x02, 0xff]);
		using var client = CreateClient(connection);
		var range = new ModbusRange(0, 9);

		var objects = await client.Read(
			ModbusObjectType.Coil, 1, range, TestContext.CancellationToken);

		Assert.AreEqual(10, objects.Count);
		Assert.IsTrue(objects.GetState(9));
	}

	/// <summary>
	/// Checks that a write is repeated after a confirmation for another address.
	/// </summary>
	[TestMethod]
	public async Task RetryAfterOtherAddressConfirmed()
	{
		int requestCount = 0;
		var connection = new FakeConnection(request =>
			++requestCount == 1 ? [1, 6, 0x00, 0x11, 0xbe, 0xef] : request);
		using var client = CreateClient(connection, retryCount: 1);
		var objects = new ModbusCollection(ModbusObjectType.HoldingRegister);
		objects.SetUInt16(0x10, 0xbeef);

		await client.Write(1, objects, TestContext.CancellationToken);

		Assert.HasCount(2, connection.Requests);
	}

	/// <summary>
	/// Checks that the response event is raised for an exception response and contains its
	/// error code.
	/// </summary>
	[TestMethod]
	public async Task RaiseEventForExceptionResponse()
	{
		var connection = new FakeConnection(_ => [1, 0x83, (byte)ModbusError.IllegalDataAddress]);
		using var client = CreateClient(connection);
		var responseArgs = new List<ModbusClient.ResponseEventArgs>();
		client.ResponseReceived += (sender, args) => responseArgs.Add(args);
		var range = new ModbusRange(0);

		await Assert.ThrowsExactlyAsync<ModbusException>(
			() => client.Read(
				ModbusObjectType.HoldingRegister, 1, range, TestContext.CancellationToken));

		Assert.HasCount(1, responseArgs);
		Assert.AreEqual(nameof(ModbusError.IllegalDataAddress), responseArgs[0].ErrorCode);
	}

	/// <summary>
	/// Checks that the response event of a retried request only contains the data of its own
	/// response.
	/// </summary>
	[TestMethod]
	public async Task RaiseEventsWithOwnDataForRetriedRequest()
	{
		int requestCount = 0;
		var connection = new FakeConnection(request =>
			++requestCount == 1 ? [1, 6, 0x00, 0x11] : request);
		using var client = CreateClient(connection, retryCount: 1);
		var responseArgs = new List<ModbusClient.ResponseEventArgs>();
		client.ResponseReceived += (sender, args) => responseArgs.Add(args);
		var objects = new ModbusCollection(ModbusObjectType.HoldingRegister);
		objects.SetUInt16(0x10, 0xbeef);

		await client.Write(1, objects, TestContext.CancellationToken);

		Assert.HasCount(2, responseArgs);
		Assert.IsNull(responseArgs[0].StartAddress);
		Assert.IsNull(responseArgs[0].Data);
		Assert.AreEqual((ushort)0x10, responseArgs[1].StartAddress);
		Assert.AreEqual((ushort)0xbeef, responseArgs[1].Data);
	}

	#endregion Response checks

	#region Dispose

	/// <summary>
	/// Checks that a response received while the client is disposed is returned, and that the
	/// connection is closed.
	/// </summary>
	[TestMethod]
	public async Task ReturnResponseReceivedWhileDisposed()
	{
		ModbusClient? client = null;
		var connection = new FakeConnection(request =>
		{
			client!.Dispose();
			return MakeRegisterReadResponse(request);
		});
		client = CreateClient(connection);

		var objects = await client.Read(
			ModbusObjectType.HoldingRegister, 1, new ModbusRange(5), TestContext.CancellationToken);

		Assert.AreEqual(5, objects.GetUInt16(5));
		Assert.IsFalse(connection.IsOpen);
	}

	#endregion Dispose

	#region Load

	/// <summary>
	/// Checks that the load is the busy time of the connection in relation to the elapsed time.
	/// </summary>
	[TestMethod]
	public async Task ReportBusyTimeShareAsLoad()
	{
		var connection = new FakeConnection(request => MakeRegisterReadResponse(request));
		using var client = CreateClient(connection, idleTimeout: Timeout.InfiniteTimeSpan);
		await client.Read(ModbusObjectType.HoldingRegister, 1, new ModbusRange(0), TestContext.CancellationToken);
		client.GetLoad();
		var stopwatch = Stopwatch.StartNew();
		connection.BusyTimeUs = 1000;
		await Task.Delay(100, TestContext.CancellationToken);
		double minElapsedUs = stopwatch.Elapsed.TotalMicroseconds;

		double load = client.GetLoad();

		// The client measures from before the stopwatch started to after it was read
		Assert.IsGreaterThan(0.0, load);
		Assert.IsLessThanOrEqualTo(1000 / minElapsedUs, load);
	}

	/// <summary>
	/// Checks that each call reports only the busy time since the previous call.
	/// </summary>
	[TestMethod]
	public async Task ResetLoadAfterReporting()
	{
		var connection = new FakeConnection(request => MakeRegisterReadResponse(request));
		using var client = CreateClient(connection, idleTimeout: Timeout.InfiniteTimeSpan);
		await client.Read(ModbusObjectType.HoldingRegister, 1, new ModbusRange(0), TestContext.CancellationToken);
		connection.BusyTimeUs = 1000;
		client.GetLoad();
		await Task.Delay(10, TestContext.CancellationToken);

		double load = client.GetLoad();

		Assert.AreEqual(0.0, load);
	}

	#endregion Load

	#region Properties

	/// <summary>
	/// Gets or sets the context of the current test.
	/// </summary>
	public TestContext TestContext { get; set; }

	#endregion Properties
}
