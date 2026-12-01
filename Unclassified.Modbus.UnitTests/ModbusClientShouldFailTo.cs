using static Unclassified.Modbus.UnitTests.TestSupport.ClientHelper;

namespace Unclassified.Modbus.UnitTests;

/// <summary>
/// Shows how <see cref="ModbusClient"/> reports failed requests and invalid responses with a fake
/// connection.
/// </summary>
[TestClass]
public class ModbusClientShouldFailTo
{
	#region Read

	/// <summary>
	/// Checks that the busy error is thrown after all retries.
	/// </summary>
	[TestMethod]
	public async Task ReadFromDeviceBusyBeyondRetries()
	{
		var connection = new FakeConnection(_ => [1, 0x83, (byte)ModbusError.ServerDeviceBusy]);
		using var client = CreateClient(connection, retryCount: 1);

		var ex = await Assert.ThrowsExactlyAsync<ModbusException>(
			() => client.Read(ModbusObjectType.HoldingRegister, 1, new ModbusRange(0), TestContext.CancellationToken));

		Assert.AreEqual(ModbusError.ServerDeviceBusy, ex.Code);
		Assert.HasCount(2, connection.Requests);
	}

	/// <summary>
	/// Checks that other exception responses are thrown without retrying.
	/// </summary>
	[TestMethod]
	public async Task ReadWithExceptionResponse()
	{
		var connection = new FakeConnection(_ => [1, 0x83, (byte)ModbusError.IllegalDataAddress]);
		using var client = CreateClient(connection, retryCount: 3);

		var ex = await Assert.ThrowsExactlyAsync<ModbusException>(
			() => client.Read(ModbusObjectType.HoldingRegister, 1, new ModbusRange(0), TestContext.CancellationToken));

		Assert.AreEqual(ModbusError.IllegalDataAddress, ex.Code);
		Assert.HasCount(1, connection.Requests);
	}

	/// <summary>
	/// Checks that a failing connection is retried and its error is thrown after all retries.
	/// </summary>
	[TestMethod]
	public async Task ReadOverFailingConnection()
	{
		var connection = new FakeConnection(_ => throw new IOException());
		using var client = CreateClient(connection, retryCount: 2);

		await Assert.ThrowsExactlyAsync<IOException>(
			() => client.Read(ModbusObjectType.HoldingRegister, 1, new ModbusRange(0), TestContext.CancellationToken));

		Assert.HasCount(3, connection.Requests);
	}

	/// <summary>
	/// Checks that the error of a failing connection attempt is thrown without an idle timeout.
	/// </summary>
	[TestMethod]
	public async Task ReadWhenConnectFailsWithoutIdleTimeout()
	{
		var connection = new FakeConnection(request => MakeRegisterReadResponse(request))
		{
			ConnectException = new IOException()
		};
		using var client = CreateClient(connection, idleTimeout: TimeSpan.Zero);

		await Assert.ThrowsExactlyAsync<IOException>(
			() => client.Read(ModbusObjectType.HoldingRegister, 1, new ModbusRange(0), TestContext.CancellationToken));
	}

	/// <summary>
	/// Checks that a response without any of the requested objects is retried and then reported,
	/// instead of requesting the same objects again forever.
	/// </summary>
	[TestMethod]
	[DataRow(ModbusObjectType.HoldingRegister, new byte[] { 1, 3, 0 })]
	[DataRow(ModbusObjectType.HoldingRegister, new byte[] { 1, 3, 1, 0xff })]
	[DataRow(ModbusObjectType.Coil, new byte[] { 1, 1, 0 })]
	public async Task ReadFromDeviceReturningNoObjects(ModbusObjectType objectType, byte[] response)
	{
		var connection = new FakeConnection(_ => response);
		using var client = CreateClient(connection, retryCount: 1);

		var ex = await Assert.ThrowsExactlyAsync<ModbusException>(
			() => client.Read(objectType, 1, new ModbusRange(0, 1), TestContext.CancellationToken));

		Assert.AreEqual(ModbusError.IncompleteResponse, ex.Code);
		Assert.HasCount(2, connection.Requests);
	}

	/// <summary>
	/// Checks that a request whose connection fails because the client is disposed is reported as
	/// disposed and not retried.
	/// </summary>
	[TestMethod]
	public async Task ReadWhenDisposedDuringRequest()
	{
		ModbusClient? client = null;
		var connection = new FakeConnection(_ =>
		{
			client!.Dispose();
			throw new IOException();
		});
		client = CreateClient(connection, retryCount: 3);

		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(
			() => client.Read(ModbusObjectType.HoldingRegister, 1, new ModbusRange(0), TestContext.CancellationToken));

		Assert.HasCount(1, connection.Requests);
	}

	/// <summary>
	/// Checks that a cancelled request is reported as cancelled, not as a timeout, and is not
	/// retried.
	/// </summary>
	[TestMethod]
	public async Task ReadWhenCancelled()
	{
		var connection = new FakeConnection(request => MakeRegisterReadResponse(request))
		{
			IsUnanswered = _ => true
		};
		using var client = CreateClient(connection, retryCount: 3);
		using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

		// Base type only: the connection wait or retry delay may throw TaskCanceledException
		await Assert.ThrowsAsync<OperationCanceledException>(
			() => client.Read(ModbusObjectType.HoldingRegister, 1, new ModbusRange(0), cts.Token));

		Assert.HasCount(1, connection.Requests);
	}

	/// <summary>
	/// Checks that requests of a disposed client are rejected without connecting.
	/// </summary>
	[TestMethod]
	[DynamicData(nameof(Requests))]
	public async Task SendRequestAfterDispose(Func<ModbusClient, Task> sendRequest)
	{
		var connection = new FakeConnection(request => request);
		var client = CreateClient(connection);
		client.Dispose();

		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => sendRequest(client));

		Assert.AreEqual(0, connection.OpenCount);
	}

	/// <summary>
	/// Sends a read, a write and a device identification request.
	/// </summary>
	public static IEnumerable<object[]> Requests =>
	[
		[(Func<ModbusClient, Task>)(c => c.Read(ModbusObjectType.HoldingRegister, 1, new ModbusRange(0)))],
		[(Func<ModbusClient, Task>)(c => c.Write(1, new ModbusCollection([new ModbusCoil { Address = 0 }])))],
		[(Func<ModbusClient, Task>)(c => c.ReadDeviceIdentification(1))]
	];

	#endregion Read

	#region Write

	/// <summary>
	/// Checks that a different confirmed value is reported and not retried, and that it keeps the
	/// connection, as the response belongs to the request.
	/// </summary>
	[TestMethod]
	public async Task WriteWithDifferentValueConfirmed()
	{
		var connection = new FakeConnection(_ => [1, 6, 0x00, 0x10, 0x00, 0x00]);
		using var client = CreateClient(connection, retryCount: 3);
		var objects = new ModbusCollection(ModbusObjectType.HoldingRegister);
		objects.SetUInt16(0x10, 0xbeef);

		var ex = await Assert.ThrowsExactlyAsync<ModbusException>(
			() => client.Write(1, objects, TestContext.CancellationToken));

		Assert.AreEqual(ModbusError.WriteMismatch, ex.Code);
		Assert.HasCount(1, connection.Requests);
		Assert.IsTrue(connection.IsOpen);
	}

	/// <summary>
	/// Checks that a different confirmed coil state is reported.
	/// </summary>
	[TestMethod]
	public async Task WriteCoilWithOtherStateConfirmed()
	{
		var connection = new FakeConnection(_ => [1, 5, 0x00, 0x03, 0x00, 0x00]);
		using var client = CreateClient(connection);
		var objects = new ModbusCollection(ModbusObjectType.Coil);
		objects.SetState(3, true);

		var ex = await Assert.ThrowsExactlyAsync<ModbusException>(
			() => client.Write(1, objects, TestContext.CancellationToken));

		Assert.AreEqual(ModbusError.WriteMismatch, ex.Code);
	}

	/// <summary>
	/// Checks that a multiple write confirmation of zero objects is reported instead of writing
	/// the same objects again.
	/// </summary>
	[TestMethod]
	public async Task WriteWithZeroObjectsConfirmed()
	{
		var connection = new FakeConnection(_ => [1, 16, 0x00, 0x10, 0x00, 0x00]);
		using var client = CreateClient(connection, retryCount: 3);
		var objects = new ModbusCollection(ModbusObjectType.HoldingRegister);
		objects.SetUInt32(0x10, 0x11112222);

		var ex = await Assert.ThrowsExactlyAsync<ModbusException>(
			() => client.Write(1, objects, TestContext.CancellationToken));

		Assert.AreEqual(ModbusError.WriteMismatch, ex.Code);
		Assert.HasCount(1, connection.Requests);
	}

	#endregion Write

	#region Read device identification

	/// <summary>
	/// Checks that a next object ID that does not advance is reported instead of reading in an
	/// endless loop.
	/// </summary>
	[TestMethod]
	public async Task ReadDeviceIdentificationWithNextObjectIdNotAdvancing()
	{
		var connection = new FakeConnection(_ =>
			[
				1, 43, 14, 1, 0x01,
				0xff,   // More follows: yes
				0x00,   // Next object ID
				1, 0x00, 1, (byte)'V'
			]);
		using var client = CreateClient(connection);

		var ex = await Assert.ThrowsExactlyAsync<ModbusException>(
			() => client.ReadDeviceIdentification(1, TestContext.CancellationToken));

		Assert.AreEqual(ModbusError.ReadDeviceIdentificationLoop, ex.Code);
		Assert.HasCount(1, connection.Requests);
	}

	/// <summary>
	/// Checks that the error code of an exception response that echoes the MEI type before it is
	/// taken from the following byte.
	/// </summary>
	[TestMethod]
	public async Task ReadDeviceIdentificationWithErrorCodeAfterMeiType()
	{
		var connection = new FakeConnection(
			_ => [1, 0xab, 14, (byte)ModbusError.IllegalDataAddress]);
		using var client = CreateClient(connection);

		var ex = await Assert.ThrowsExactlyAsync<ModbusException>(
			() => client.ReadDeviceIdentification(1, TestContext.CancellationToken));

		Assert.AreEqual(ModbusError.IllegalDataAddress, ex.Code);
	}

	/// <summary>
	/// Checks that an object whose value is shorter than its length is reported as incomplete.
	/// </summary>
	[TestMethod]
	public async Task ReadDeviceIdentificationWithTruncatedObject()
	{
		var connection = new FakeConnection(
			_ => [1, 43, 14, 1, 0x01, 0x00, 0x00, 1, 0x00, 5, (byte)'A', (byte)'B']);
		using var client = CreateClient(connection);

		var ex = await Assert.ThrowsExactlyAsync<ModbusException>(
			() => client.ReadDeviceIdentification(1, TestContext.CancellationToken));

		Assert.AreEqual(ModbusError.IncompleteResponse, ex.Code);
	}

	#endregion Read device identification

	#region Response checks

	/// <summary>
	/// Checks that a response for another function is rejected.
	/// </summary>
	[TestMethod]
	public async Task ReadWithResponseForOtherFunction()
	{
		var connection = new FakeConnection(_ => [1, 4, 2, 0x00, 0x01]);
		using var client = CreateClient(connection);
		var range = new ModbusRange(0);

		var ex = await Assert.ThrowsExactlyAsync<ModbusException>(
			() => client.Read(
				ModbusObjectType.HoldingRegister, 1, range, TestContext.CancellationToken));

		Assert.AreEqual(ModbusError.FunctionCodeMismatch, ex.Code);
	}

	/// <summary>
	/// Checks that an exception response for another function is rejected instead of being
	/// reported as the exception.
	/// </summary>
	[TestMethod]
	public async Task ReadWithExceptionResponseForOtherFunction()
	{
		var connection = new FakeConnection(_ => [1, 0x84, (byte)ModbusError.IllegalDataAddress]);
		using var client = CreateClient(connection);
		var range = new ModbusRange(0);

		var ex = await Assert.ThrowsExactlyAsync<ModbusException>(
			() => client.Read(
				ModbusObjectType.HoldingRegister, 1, range, TestContext.CancellationToken));

		Assert.AreEqual(ModbusError.FunctionCodeMismatch, ex.Code);
	}

	/// <summary>
	/// Checks that a write response for another function is rejected.
	/// </summary>
	[TestMethod]
	public async Task WriteWithResponseForOtherFunction()
	{
		var connection = new FakeConnection(_ => [1, 16, 0x00, 0x10, 0x00, 0x01]);
		using var client = CreateClient(connection);
		var objects = new ModbusCollection(ModbusObjectType.HoldingRegister);
		objects.SetUInt16(0x10, 0xbeef);

		var ex = await Assert.ThrowsExactlyAsync<ModbusException>(
			() => client.Write(1, objects, TestContext.CancellationToken));

		Assert.AreEqual(ModbusError.FunctionCodeMismatch, ex.Code);
	}

	/// <summary>
	/// Checks that a response from another device is rejected.
	/// </summary>
	[TestMethod]
	public async Task ReadWithResponseFromOtherDevice()
	{
		var connection = new FakeConnection(_ => [2, 3, 2, 0x00, 0x01]);
		using var client = CreateClient(connection);
		var range = new ModbusRange(0);

		var ex = await Assert.ThrowsExactlyAsync<ModbusException>(
			() => client.Read(
				ModbusObjectType.HoldingRegister, 1, range, TestContext.CancellationToken));

		Assert.AreEqual(ModbusError.DeviceIdMismatch, ex.Code);
	}

	/// <summary>
	/// Checks that a write confirmation for another address is retried and then reported.
	/// </summary>
	[TestMethod]
	public async Task WriteWithOtherAddressConfirmed()
	{
		var connection = new FakeConnection(_ => [1, 6, 0x00, 0x11, 0xbe, 0xef]);
		using var client = CreateClient(connection, retryCount: 1);
		var objects = new ModbusCollection(ModbusObjectType.HoldingRegister);
		objects.SetUInt16(0x10, 0xbeef);

		var ex = await Assert.ThrowsExactlyAsync<ModbusException>(
			() => client.Write(1, objects, TestContext.CancellationToken));

		Assert.AreEqual(ModbusError.AddressMismatch, ex.Code);
		Assert.HasCount(2, connection.Requests);
	}

	/// <summary>
	/// Checks that an incomplete response is retried and then reported.
	/// </summary>
	[TestMethod]
	public async Task ReadWithIncompleteResponse()
	{
		var connection = new FakeConnection(_ => [1, 3, 4, 0x00]);
		using var client = CreateClient(connection, retryCount: 1);
		var range = new ModbusRange(0, 1);

		var ex = await Assert.ThrowsExactlyAsync<ModbusException>(
			() => client.Read(
				ModbusObjectType.HoldingRegister, 1, range, TestContext.CancellationToken));

		Assert.AreEqual(ModbusError.IncompleteResponse, ex.Code);
		Assert.HasCount(2, connection.Requests);
	}

	#endregion Response checks

	#region Properties

	/// <summary>
	/// Gets or sets the context of the current test.
	/// </summary>
	public TestContext TestContext { get; set; }

	#endregion Properties
}
