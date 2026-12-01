using static Unclassified.Modbus.UnitTests.TestSupport.RequestHandlerHelper;

namespace Unclassified.Modbus.UnitTests;

/// <summary>
/// Shows how <see cref="ModbusRequestHandler"/> responds to invalid requests and handler errors
/// with exception responses.
/// </summary>
[TestClass]
public class ModbusRequestHandlerShouldFailTo
{
	#region Read requests

	/// <summary>
	/// Checks that a count outside the protocol limits is rejected.
	/// </summary>
	[TestMethod]
	[DataRow((byte)3, 0)]
	[DataRow((byte)3, 126)]
	[DataRow((byte)4, 126)]
	[DataRow((byte)1, 2001)]
	[DataRow((byte)2, 2001)]
	public async Task ReadInvalidCount(byte functionCode, int count)
	{
		byte[] response = await Handle(
			new MemoryRequestHandler(),
			[1, functionCode, 0x00, 0x00, (byte)(count >> 8), (byte)(count & 0xff)]);

		AssertException(response, functionCode, ModbusError.IllegalDataValue);
	}

	/// <summary>
	/// Checks that a range beyond the last address is rejected.
	/// </summary>
	[TestMethod]
	public async Task ReadBeyondAddressSpace()
	{
		var handler = new MemoryRequestHandler();
		handler.HoldingRegisters[0xffff] = 1;

		byte[] response = await Handle(handler, [1, 3, 0xff, 0xff, 0x00, 0x02]);

		AssertException(response, 3, ModbusError.IllegalDataAddress);
	}

	/// <summary>
	/// Checks that a request without the count is rejected.
	/// </summary>
	[TestMethod]
	public async Task ReadWithoutCount()
	{
		byte[] response = await Handle(new MemoryRequestHandler(), [1, 3, 0x00, 0x00]);

		AssertException(response, 3, ModbusError.IllegalDataValue);
	}

	/// <summary>
	/// Checks that an address that the handler does not provide is rejected.
	/// </summary>
	[TestMethod]
	public async Task ReadMissingObject()
	{
		var handler = new MemoryRequestHandler();
		handler.HoldingRegisters[0] = 1;

		byte[] response = await Handle(handler, [1, 3, 0x00, 0x00, 0x00, 0x02]);

		AssertException(response, 3, ModbusError.IllegalDataAddress);
	}

	#endregion Read requests

	#region Write requests

	/// <summary>
	/// Checks that coil values other than ON and OFF are rejected.
	/// </summary>
	[TestMethod]
	public async Task WriteSingleCoilWithInvalidValue()
	{
		var handler = new MemoryRequestHandler();

		byte[] response = await Handle(handler, [1, 5, 0x00, 0x03, 0x12, 0x34]);

		AssertException(response, 5, ModbusError.IllegalDataValue);
		Assert.IsEmpty(handler.Coils);
	}

	/// <summary>
	/// Checks that more than the maximum number of coils cannot be written.
	/// </summary>
	[TestMethod]
	public async Task WriteMoreThanMaxCoilCount()
	{
		var handler = new MemoryRequestHandler();

		byte[] response = await Handle(handler, MakeWriteCoilsRequest(1969));

		AssertException(response, 15, ModbusError.IllegalDataValue);
		Assert.IsEmpty(handler.WrittenRanges);
	}

	/// <summary>
	/// Checks that a register count outside the protocol limits is rejected.
	/// </summary>
	[TestMethod]
	[DataRow(0)]
	[DataRow(124)]
	public async Task WriteInvalidRegisterCount(int count)
	{
		var handler = new MemoryRequestHandler();

		byte[] response = await Handle(handler, MakeWriteRegistersRequest(count));

		AssertException(response, 16, ModbusError.IllegalDataValue);
		Assert.IsEmpty(handler.WrittenRanges);
	}

	/// <summary>
	/// Checks that a single write request without the complete value is rejected.
	/// </summary>
	[TestMethod]
	public async Task WriteSingleRegisterWithoutValue()
	{
		var handler = new MemoryRequestHandler();

		byte[] response = await Handle(handler, [1, 6, 0x00, 0x10, 0xbe]);

		AssertException(response, 6, ModbusError.IllegalDataValue);
		Assert.IsEmpty(handler.WrittenRanges);
	}

	/// <summary>
	/// Checks that a multiple write request without the byte count is rejected.
	/// </summary>
	[TestMethod]
	public async Task WriteMultipleRegistersWithoutByteCount()
	{
		var handler = new MemoryRequestHandler();

		byte[] response = await Handle(handler, [1, 16, 0x00, 0x00, 0x00, 0x01]);

		AssertException(response, 16, ModbusError.IllegalDataValue);
		Assert.IsEmpty(handler.WrittenRanges);
	}

	/// <summary>
	/// Checks that a byte count that does not match the register count is rejected.
	/// </summary>
	[TestMethod]
	public async Task WriteMultipleRegistersWithByteCountMismatch()
	{
		var handler = new MemoryRequestHandler();

		byte[] response = await Handle(handler, [1, 16, 0x00, 0x00, 0x00, 0x02, 3, 1, 2, 3]);

		AssertException(response, 16, ModbusError.IllegalDataValue);
		Assert.IsEmpty(handler.WrittenRanges);
	}

	/// <summary>
	/// Checks that a request with less data than indicated is rejected.
	/// </summary>
	[TestMethod]
	public async Task WriteMultipleRegistersWithMissingData()
	{
		var handler = new MemoryRequestHandler();

		byte[] response = await Handle(handler, [1, 16, 0x00, 0x00, 0x00, 0x02, 4, 1, 2]);

		AssertException(response, 16, ModbusError.IllegalDataValue);
		Assert.IsEmpty(handler.WrittenRanges);
	}

	/// <summary>
	/// Checks that a range beyond the last address is rejected.
	/// </summary>
	[TestMethod]
	public async Task WriteMultipleRegistersBeyondAddressSpace()
	{
		var handler = new MemoryRequestHandler();

		byte[] response = await Handle(handler, [1, 16, 0xff, 0xff, 0x00, 0x02, 4, 0, 0, 0, 0]);

		AssertException(response, 16, ModbusError.IllegalDataAddress);
		Assert.IsEmpty(handler.WrittenRanges);
	}

	#endregion Write requests

	#region Errors and other requests

	/// <summary>
	/// Checks that a <see cref="ModbusException"/> from the handler is sent with its code.
	/// </summary>
	[TestMethod]
	public async Task ReadWhenHandlerThrowsModbusException()
	{
		var handler = new MemoryRequestHandler
		{
			Exception = new ModbusException(ModbusError.ServerDeviceBusy)
		};

		byte[] response = await Handle(handler, [1, 3, 0x00, 0x00, 0x00, 0x01]);

		AssertException(response, 3, ModbusError.ServerDeviceBusy);
	}

	/// <summary>
	/// Checks that other exceptions from the handler are sent as a server device failure.
	/// </summary>
	[TestMethod]
	public async Task WriteWhenHandlerThrowsOtherException()
	{
		var handler = new MemoryRequestHandler
		{
			Exception = new InvalidOperationException()
		};

		byte[] response = await Handle(handler, [1, 6, 0x00, 0x00, 0x00, 0x01]);

		AssertException(response, 6, ModbusError.ServerDeviceFailure);
	}

	/// <summary>
	/// Checks that client-side error codes, which cannot be sent, result in a server device
	/// failure.
	/// </summary>
	[TestMethod]
	public async Task ReadWhenHandlerThrowsClientSideErrorCode()
	{
		var handler = new MemoryRequestHandler
		{
			Exception = new ModbusException(ModbusError.CrcMismatch)
		};

		byte[] response = await Handle(handler, [1, 3, 0x00, 0x00, 0x00, 0x01]);

		AssertException(response, 3, ModbusError.ServerDeviceFailure);
	}

	/// <summary>
	/// Checks that a cancellation of the request is passed on instead of responded to.
	/// </summary>
	[TestMethod]
	public async Task HandleCancelledRequest()
	{
		using var cts = new CancellationTokenSource();
		cts.Cancel();
		var handler = new MemoryRequestHandler
		{
			Exception = new OperationCanceledException(cts.Token)
		};
		byte[] request = [1, 3, 0x00, 0x00, 0x00, 0x01];
		byte[] response = new byte[254];

		await Assert.ThrowsExactlyAsync<OperationCanceledException>(
			() => handler.HandleRequest(request, response, cts.Token));
	}

	/// <summary>
	/// Checks that a cancellation from the handler without a cancelled request is sent as a
	/// server device failure.
	/// </summary>
	[TestMethod]
	public async Task ReadWhenHandlerThrowsCancellationOfOtherOperation()
	{
		var handler = new MemoryRequestHandler
		{
			Exception = new OperationCanceledException()
		};

		byte[] response = await Handle(handler, [1, 3, 0x00, 0x00, 0x00, 0x01]);

		AssertException(response, 3, ModbusError.ServerDeviceFailure);
	}

	/// <summary>
	/// Checks that unsupported function codes are rejected.
	/// </summary>
	[TestMethod]
	public async Task HandleUnsupportedFunction()
	{
		byte[] response = await Handle(new MemoryRequestHandler(), [1, 43, 14, 1, 0]);

		AssertException(response, 43, ModbusError.IllegalFunction);
	}

	/// <summary>
	/// Checks that the base class rejects reading and writing.
	/// </summary>
	[TestMethod]
	public async Task ReadOrWriteWithBaseHandler()
	{
		var handler = new ModbusRequestHandler();

		byte[] readResponse = await Handle(handler, [1, 1, 0x00, 0x00, 0x00, 0x01]);
		byte[] writeResponse = await Handle(handler, [1, 6, 0x00, 0x00, 0x00, 0x01]);

		AssertException(readResponse, 1, ModbusError.IllegalFunction);
		AssertException(writeResponse, 6, ModbusError.IllegalFunction);
	}

	#endregion Errors and other requests
}
