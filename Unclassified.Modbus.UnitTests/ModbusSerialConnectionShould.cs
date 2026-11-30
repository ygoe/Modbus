namespace Unclassified.Modbus.UnitTests;

/// <summary>
/// Shows how <see cref="ModbusSerialConnection"/> detects the end of an RTU response frame.
/// </summary>
[TestClass]
public class ModbusSerialConnectionShould
{
	#region Private data

	/// <summary>
	/// A complete response body to a read device identification request with 3 objects.
	/// </summary>
	private static readonly byte[] deviceIdentificationResponse =
	[
		1, 43, 14, 1, 0x01, 0x00, 0x00,
		3,   // Number of objects
		0x00, 3, (byte)'A', (byte)'B', (byte)'C',
		0x01, 2, (byte)'P', (byte)'1',
		0x02, 3, (byte)'1', (byte)'.', (byte)'0'
	];

	#endregion Private data

	#region GetResponseBodyLength

	/// <summary>
	/// Checks that the length is unknown before the function code and the next byte are
	/// received.
	/// </summary>
	[TestMethod]
	public void ReportUnknownLengthOfTooShortResponse()
	{
		Assert.AreEqual(-1, ModbusSerialConnection.GetResponseBodyLength([]));
		Assert.AreEqual(-1, ModbusSerialConnection.GetResponseBodyLength([1, 3]));
	}

	/// <summary>
	/// Checks that the length of a read response is taken from its byte count.
	/// </summary>
	[TestMethod]
	[DataRow((byte)1)]
	[DataRow((byte)2)]
	[DataRow((byte)3)]
	[DataRow((byte)4)]
	public void TakeReadResponseLengthFromByteCount(byte functionCode)
	{
		Assert.AreEqual(3 + 4, ModbusSerialConnection.GetResponseBodyLength([1, functionCode, 4]));
	}

	/// <summary>
	/// Checks the fixed length of write responses.
	/// </summary>
	[TestMethod]
	[DataRow((byte)5)]
	[DataRow((byte)6)]
	[DataRow((byte)15)]
	[DataRow((byte)16)]
	public void ProvideFixedWriteResponseLength(byte functionCode)
	{
		Assert.AreEqual(6, ModbusSerialConnection.GetResponseBodyLength([1, functionCode, 0]));
	}

	/// <summary>
	/// Checks the fixed length of exception responses.
	/// </summary>
	[TestMethod]
	public void ProvideFixedExceptionResponseLength()
	{
		Assert.AreEqual(3, ModbusSerialConnection.GetResponseBodyLength([1, 0x83, 2]));
	}

	/// <summary>
	/// Checks that the length of a device identification response includes all objects.
	/// </summary>
	[TestMethod]
	public void IncludeAllObjectsInDeviceIdentificationLength()
	{
		int length = ModbusSerialConnection.GetResponseBodyLength(deviceIdentificationResponse);

		Assert.AreEqual(deviceIdentificationResponse.Length, length);
	}

	/// <summary>
	/// Checks that a device identification response without objects ends after its header.
	/// </summary>
	[TestMethod]
	public void EndDeviceIdentificationWithoutObjectsAfterHeader()
	{
		int length = ModbusSerialConnection.GetResponseBodyLength(
			[1, 43, 14, 1, 0x01, 0x00, 0x00, 0]);

		Assert.AreEqual(8, length);
	}

	/// <summary>
	/// Checks that the length of a device identification response is unknown until the
	/// header and each object's length are received.
	/// </summary>
	[TestMethod]
	[DataRow(7)]
	[DataRow(8)]
	[DataRow(9)]
	[DataRow(13)]
	[DataRow(14)]
	public void ReportUnknownLengthOfIncompleteDeviceIdentification(int receivedLength)
	{
		int length = ModbusSerialConnection.GetResponseBodyLength(
			deviceIdentificationResponse.AsSpan(0, receivedLength));

		Assert.AreEqual(-1, length);
	}

	#endregion GetResponseBodyLength

	#region ExtractResponseBody

	/// <summary>
	/// Checks that bytes received after the CRC are ignored and the response body is returned.
	/// </summary>
	[TestMethod]
	public void IgnoreBytesAfterResponseFrame()
	{
		byte[] received = [1, 3, 2, 0x00, 0x01, 0x79, 0x84, 0x00];
		int responseLength = ModbusSerialConnection.GetResponseBodyLength(received);

		byte[] responseBody = ModbusSerialConnection.ExtractResponseBody(
			received, responseLength, null).ToArray();

		CollectionAssert.AreEqual(new byte[] { 1, 3, 2, 0x00, 0x01 }, responseBody);
	}

	#endregion ExtractResponseBody

	#region MakeMessageFrame

	/// <summary>
	/// Checks that the CRC is appended to the request body with the low byte first.
	/// </summary>
	[TestMethod]
	public void AppendCrcLowByteFirst()
	{
		byte[] frame = ModbusSerialConnection.MakeMessageFrame([1, 3, 0x00, 0x00, 0x00, 0x0a]).ToArray();

		CollectionAssert.AreEqual(new byte[] { 1, 3, 0x00, 0x00, 0x00, 0x0a, 0xc5, 0xcd }, frame);
	}

	#endregion MakeMessageFrame
}
