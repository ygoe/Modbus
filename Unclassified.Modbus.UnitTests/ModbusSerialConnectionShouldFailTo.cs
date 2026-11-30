namespace Unclassified.Modbus.UnitTests;

/// <summary>
/// Shows how <see cref="ModbusSerialConnection"/> rejects RTU response frames it cannot measure or check.
/// </summary>
[TestClass]
public class ModbusSerialConnectionShouldFailTo
{
	/// <summary>
	/// Checks that responses to unsupported functions are rejected as not belonging to the
	/// request, so that the client retries and finally closes the connection.
	/// </summary>
	[TestMethod]
	public void GetResponseBodyLengthOfUnsupportedFunction()
	{
		var ex = Assert.ThrowsExactly<ModbusException>(
			() => ModbusSerialConnection.GetResponseBodyLength([1, 7, 0]));

		Assert.AreEqual(ModbusError.FunctionCodeMismatch, ex.Code);
	}

	/// <summary>
	/// Checks that a response frame with a wrong CRC is rejected.
	/// </summary>
	[TestMethod]
	public void ExtractResponseBodyWithWrongCrc()
	{
		byte[] received = [1, 3, 2, 0x00, 0x01, 0x84, 0x79];

		var ex = Assert.ThrowsExactly<ModbusException>(
			() => { ModbusSerialConnection.ExtractResponseBody(received, 5, null); });

		Assert.AreEqual(ModbusError.CrcMismatch, ex.Code);
	}
}
