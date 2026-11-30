namespace Unclassified.Modbus.UnitTests.TestSupport;

/// <summary>
/// Passes request bodies to a <see cref="ModbusRequestHandler"/> and checks its response bodies.
/// </summary>
internal static class RequestHandlerHelper
{
	#region Public methods

	/// <summary>
	/// Checks that the response body is an exception response.
	/// </summary>
	public static void AssertException(byte[] response, byte functionCode, ModbusError error)
	{
		byte[] expected = [1, (byte)(functionCode | 0x80), (byte)error];
		CollectionAssert.AreEqual(expected, response);
	}

	/// <summary>
	/// Passes the request body to the handler and returns the response body.
	/// </summary>
	public static async Task<byte[]> Handle(ModbusRequestHandler handler, byte[] request)
	{
		byte[] response = new byte[254];
		int length = await handler.HandleRequest(request, response);
		return response[..length];
	}

	/// <summary>
	/// Creates a request body that writes OFF to the specified number of coils from address 0.
	/// </summary>
	public static byte[] MakeWriteCoilsRequest(int count)
	{
		int byteCount = (count + 7) / 8;
		byte[] request = new byte[7 + byteCount];
		request[0] = 1;
		request[1] = 15;   // WriteCoils
		request[4] = (byte)(count >> 8);
		request[5] = (byte)(count & 0xff);
		request[6] = (byte)byteCount;
		return request;
	}

	/// <summary>
	/// Creates a request body that writes 0 to the specified number of holding registers from
	/// address 0.
	/// </summary>
	public static byte[] MakeWriteRegistersRequest(int count)
	{
		int byteCount = count * 2;
		byte[] request = new byte[7 + byteCount];
		request[0] = 1;
		request[1] = 16;   // WriteHoldingRegisters
		request[4] = (byte)(count >> 8);
		request[5] = (byte)(count & 0xff);
		request[6] = (byte)(byteCount & 0xff);
		return request;
	}

	#endregion Public methods
}
