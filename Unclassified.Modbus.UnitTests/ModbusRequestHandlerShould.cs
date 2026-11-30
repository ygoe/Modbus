using static Unclassified.Modbus.UnitTests.TestSupport.RequestHandlerHelper;

namespace Unclassified.Modbus.UnitTests;

/// <summary>
/// Shows how <see cref="ModbusRequestHandler"/> responds to request bodies.
/// </summary>
[TestClass]
public class ModbusRequestHandlerShould
{
	#region Read requests

	/// <summary>
	/// Checks that register values are sent with the high byte first.
	/// </summary>
	[TestMethod]
	public async Task ReadHoldingRegistersHighByteFirst()
	{
		var handler = new MemoryRequestHandler();
		handler.HoldingRegisters[0x10] = 0x1234;
		handler.HoldingRegisters[0x11] = 0xabcd;

		byte[] response = await Handle(handler, [7, 3, 0x00, 0x10, 0x00, 0x02]);

		CollectionAssert.AreEqual(new byte[] { 7, 3, 4, 0x12, 0x34, 0xab, 0xcd }, response);
		Assert.AreEqual((byte)7, handler.LastDeviceId);
	}

	/// <summary>
	/// Checks that coil states are sent in address order from the least significant bit.
	/// </summary>
	[TestMethod]
	public async Task ReadCoilsLeastSignificantBitFirst()
	{
		var handler = new MemoryRequestHandler();
		for (ushort address = 0; address < 10; address++)
		{
			handler.Coils[address] = address is 0 or 2 or 9;
		}

		byte[] response = await Handle(handler, [1, 1, 0x00, 0x00, 0x00, 10]);

		CollectionAssert.AreEqual(new byte[] { 1, 1, 2, 0x05, 0x02 }, response);
	}

	/// <summary>
	/// Checks that the maximum number of registers can be read.
	/// </summary>
	[TestMethod]
	public async Task ReadMaxRegisterCount()
	{
		var handler = new MemoryRequestHandler();
		MemoryRequestHandler.FillWithAddresses(handler.InputRegisters, new(0, 124));

		byte[] response = await Handle(handler, [1, 4, 0x00, 0x00, 0x00, 125]);

		Assert.HasCount(3 + 250, response);
		Assert.AreEqual((byte)250, response[2]);
		Assert.AreEqual((byte)124, response[^1]);
	}

	/// <summary>
	/// Checks that the maximum number of discrete inputs can be read.
	/// </summary>
	[TestMethod]
	public async Task ReadMaxBitCount()
	{
		var handler = new MemoryRequestHandler();
		for (ushort address = 0; address < 2000; address++)
		{
			handler.DiscreteInputs[address] = true;
		}

		byte[] response = await Handle(handler, [1, 2, 0x00, 0x00, 0x07, 0xd0]);

		Assert.HasCount(3 + 250, response);
		Assert.AreEqual((byte)250, response[2]);
		Assert.IsTrue(response[3..].All(b => b == 0xff));
	}

	/// <summary>
	/// Checks that the last address can be read.
	/// </summary>
	[TestMethod]
	public async Task ReadLastAddress()
	{
		var handler = new MemoryRequestHandler();
		handler.HoldingRegisters[0xffff] = 1;

		byte[] response = await Handle(handler, [1, 3, 0xff, 0xff, 0x00, 0x01]);

		CollectionAssert.AreEqual(new byte[] { 1, 3, 2, 0x00, 0x01 }, response);
	}

	/// <summary>
	/// Checks that objects that the handler provides outside the requested range are not sent.
	/// </summary>
	[TestMethod]
	public async Task IgnoreObjectsProvidedOutsideRange()
	{
		var handler = new SurplusRequestHandler();

		byte[] response = await Handle(handler, [1, 3, 0x00, 0x05, 0x00, 0x02]);

		CollectionAssert.AreEqual(new byte[] { 1, 3, 4, 0x00, 0x05, 0x00, 0x06 }, response);
	}

	#endregion Read requests

	#region Write requests

	/// <summary>
	/// Checks that the coil values ON and OFF are accepted and the request is echoed.
	/// </summary>
	[TestMethod]
	[DataRow((byte)0xff, true)]
	[DataRow((byte)0x00, false)]
	public async Task WriteSingleCoil(byte valueHighByte, bool expected)
	{
		var handler = new MemoryRequestHandler();
		byte[] request = [1, 5, 0x00, 0x03, valueHighByte, 0x00];

		byte[] response = await Handle(handler, request);

		CollectionAssert.AreEqual(request, response);
		Assert.AreEqual(expected, handler.Coils[3]);
	}

	/// <summary>
	/// Checks that a single register is written and the request is echoed.
	/// </summary>
	[TestMethod]
	public async Task WriteSingleRegister()
	{
		var handler = new MemoryRequestHandler();
		byte[] request = [1, 6, 0x00, 0x10, 0xbe, 0xef];

		byte[] response = await Handle(handler, request);

		CollectionAssert.AreEqual(request, response);
		Assert.AreEqual((ushort)0xbeef, handler.HoldingRegisters[0x10]);
	}

	/// <summary>
	/// Checks that coil states are read in address order from the least significant bit.
	/// </summary>
	[TestMethod]
	public async Task WriteMultipleCoilsLeastSignificantBitFirst()
	{
		var handler = new MemoryRequestHandler();

		byte[] response = await Handle(handler, [1, 15, 0x00, 0x00, 0x00, 10, 2, 0x05, 0x02]);

		CollectionAssert.AreEqual(new byte[] { 1, 15, 0x00, 0x00, 0x00, 10 }, response);
		CollectionAssert.AreEqual(new[] { new ModbusRange(0, 9) }, handler.WrittenRanges);
		bool[] states = [.. Enumerable.Range(0, 10).Select(a => handler.Coils[(ushort)a])];
		CollectionAssert.AreEqual(
			new[] { true, false, true, false, false, false, false, false, false, true },
			states);
	}

	/// <summary>
	/// Checks that register values are read with the high byte first.
	/// </summary>
	[TestMethod]
	public async Task WriteMultipleRegistersHighByteFirst()
	{
		var handler = new MemoryRequestHandler();

		byte[] response = await Handle(
			handler,
			[1, 16, 0x00, 0x20, 0x00, 0x02, 4, 0x12, 0x34, 0x56, 0x78]);

		CollectionAssert.AreEqual(new byte[] { 1, 16, 0x00, 0x20, 0x00, 0x02 }, response);
		Assert.AreEqual((ushort)0x1234, handler.HoldingRegisters[0x20]);
		Assert.AreEqual((ushort)0x5678, handler.HoldingRegisters[0x21]);
	}

	/// <summary>
	/// Checks that the maximum number of coils can be written.
	/// </summary>
	[TestMethod]
	public async Task WriteMaxCoilCount()
	{
		var handler = new MemoryRequestHandler();

		byte[] response = await Handle(handler, MakeWriteCoilsRequest(1968));

		CollectionAssert.AreEqual(new byte[] { 1, 15, 0x00, 0x00, 0x07, 0xb0 }, response);
	}

	/// <summary>
	/// Checks that the maximum number of registers can be written.
	/// </summary>
	[TestMethod]
	public async Task WriteMaxRegisterCount()
	{
		var handler = new MemoryRequestHandler();

		byte[] response = await Handle(handler, MakeWriteRegistersRequest(123));

		CollectionAssert.AreEqual(new byte[] { 1, 16, 0x00, 0x00, 0x00, 123 }, response);
		CollectionAssert.AreEqual(new[] { new ModbusRange(0, 122) }, handler.WrittenRanges);
	}

	#endregion Write requests

	#region Other requests

	/// <summary>
	/// Checks that a request without a function code is not responded to.
	/// </summary>
	[TestMethod]
	public async Task IgnoreRequestWithoutFunctionCode()
	{
		byte[] response = await Handle(new MemoryRequestHandler(), [1]);

		Assert.IsEmpty(response);
	}

	#endregion Other requests

	#region Nested types

	/// <summary>
	/// A request handler that provides holding registers 0 to 9 for every read request,
	/// regardless of the requested range, with values that equal their addresses.
	/// </summary>
	private sealed class SurplusRequestHandler : ModbusRequestHandler
	{
		/// <inheritdoc/>
		protected override Task ProvideReadData(
			byte deviceId,
			ModbusRange range,
			ModbusCollection objects,
			CancellationToken cancellationToken)
		{
			for (int address = 0; address < 10; address++)
			{
				objects.SetUInt16(address, (ushort)address);
			}
			return Task.CompletedTask;
		}
	}

	#endregion Nested types
}
