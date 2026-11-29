namespace Unclassified.Modbus.UnitTests;

/// <summary>
/// Shows how <see cref="ModbusSerialConnection"/> rejects RTU response frames it cannot measure.
/// </summary>
[TestClass]
public class ModbusSerialConnectionShouldFailTo
{
	/// <summary>
	/// Checks that responses to unsupported functions are rejected.
	/// </summary>
	[TestMethod]
	public void GetResponseBodyLengthOfUnsupportedFunction()
	{
		Assert.ThrowsExactly<NotImplementedException>(
			() => ModbusSerialConnection.GetResponseBodyLength([1, 7, 0]));
	}
}
