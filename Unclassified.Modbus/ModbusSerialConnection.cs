using System.IO.Ports;
using Microsoft.Extensions.Logging;
using Unclassified.Modbus.Util;

namespace Unclassified.Modbus;

/// <summary>
/// A client connection to a Modbus server over a serial line.
/// </summary>
internal class ModbusSerialConnection : IModbusConnection
{
	private readonly ILogger? logger;
	private SerialPort? serialPort;
	private RS485? rs485;
	private double timeUsPerByte;
	private readonly byte[] buffer = new byte[270];   // Protocol allows 256 = 254 + RTU-specific header
	private long loadBusyTimeUs;

	public ModbusSerialConnection(ILogger? logger)
	{
		this.logger = logger;
	}

	public bool IsOpen => serialPort?.IsOpen == true;

	internal void Connect(string portName, int baudRate, Parity parity, StopBits? stopBitsOverride)
	{
		try
		{
			rs485 = new RS485(portName);
		}
		catch (Exception ex)
		{
			logger?.LogWarning(ex, "Serial driver could not be set to RS-485.");
		}

		var stopBits = stopBitsOverride ?? (parity == Parity.None ? StopBits.Two : StopBits.One);
		serialPort = new SerialPort(portName, baudRate, parity, 8, stopBits);
		if (logger?.IsEnabled(LogLevel.Debug) == true)
			logger?.LogDebug("Opening {PortName} at {Config}...", portName, serialPort.GetParamDescription());
		serialPort.OpenClean();
		logger?.LogDebug("Serial port opened");

		double bitsPerByte = 1 + 8;   // Start bit and data bits
		if (parity != Parity.None)
			bitsPerByte += 1;
		if (stopBitsOverride == StopBits.None)
			bitsPerByte += 0;
		else if (stopBitsOverride == StopBits.One)
			bitsPerByte += 1;
		else if (stopBitsOverride == StopBits.OnePointFive)
			bitsPerByte += 1.5;
		else if (stopBitsOverride == StopBits.Two)
			bitsPerByte += 2;
		else
			bitsPerByte += parity == Parity.None ? 2 : 1;
		timeUsPerByte = 1000000 * bitsPerByte / baudRate;
	}

	public async Task<ReadOnlyMemory<byte>> SendRequest(
		ReadOnlyMemory<byte> requestBody,
		CancellationToken cancellationToken = default)
	{
		if (serialPort == null)
			throw new InvalidOperationException("Connection not opened.");

		// Clear all data (ignore excess unread data from previous responses)
		await serialPort.BaseStream.FlushAsync(cancellationToken).NoSync();
		serialPort.DiscardInBuffer();
		serialPort.DiscardOutBuffer();

		var bytes = MakeMessageFrame(requestBody.Span);
		if (logger?.IsEnabled(LogLevel.Trace) == true)
			logger?.LogTrace("Sending: {HexData}", bytes.Span.ToHexString());
		await serialPort.WriteAsync(bytes, cancellationToken).NoSync();
		loadBusyTimeUs += (long)(bytes.Length * timeUsPerByte);

		// Wait for a response
		int bufferUsed = 0;
		int responseLength;
		while (true)
		{
			int readBytes = await serialPort.ReadAsync(buffer.AsMemory(bufferUsed), cancellationToken).NoSync();
			if (readBytes <= 0)
				throw new IOException(
					$"The serial port received {readBytes} bytes while waiting for a response, got {bufferUsed} bytes so far.");
			bufferUsed += readBytes;
			loadBusyTimeUs += (long)(readBytes * timeUsPerByte);
			if (logger?.IsEnabled(LogLevel.Trace) == true)
				logger?.LogTrace("Received: {HexData}", buffer.AsSpan(0, bufferUsed).ToHexString());

			responseLength = GetResponseBodyLength(buffer.AsSpan(0, bufferUsed));
			if (responseLength != -1 && bufferUsed >= responseLength + 2)
				break;
		}
		return ExtractResponseBody(buffer.AsSpan(0, bufferUsed), responseLength, logger).ToArray();
	}

	/// <summary>
	/// Returns the length of the response body from the bytes received so far.
	/// </summary>
	/// <param name="received">The bytes received so far, starting with the device ID.</param>
	/// <returns>The length of the response body without the CRC, or -1 if more bytes are needed
	///   to determine it.</returns>
	/// <exception cref="ModbusException">With <see cref="ModbusError.FunctionCodeMismatch"/> for a
	///   function code that the client does not send.</exception>
	internal static int GetResponseBodyLength(ReadOnlySpan<byte> received)
	{
		if (received.Length < 3)
			return -1;

		// There is no universal frame length indication in the RTU format, so we need to
		// interpret the body data to the extent that we can determine its length. Full
		// decoding and processing is performed at a later stage.
		int responseLength = -1;

		byte functionCode = received[1];
		if ((functionCode & 0x80) == 0)
		{
			switch (functionCode)
			{
				case (byte)FunctionCode.ReadCoils:
				case (byte)FunctionCode.ReadDiscreteInputs:
				case (byte)FunctionCode.ReadHoldingRegisters:
				case (byte)FunctionCode.ReadInputRegisters:
					responseLength = 3 + received[2];
					break;
				case (byte)FunctionCode.WriteCoil:
				case (byte)FunctionCode.WriteHoldingRegister:
				case (byte)FunctionCode.WriteCoils:
				case (byte)FunctionCode.WriteHoldingRegisters:
					responseLength = 6;
					break;
				case (byte)FunctionCode.ReadDeviceIdentification:
					if (received.Length < 8)
						break;
					responseLength = 8;
					byte count = received[7];
					// NOTE: This count value is underspecified and might be wrong.
					//       See ModbusClient.DecodeReadIdResponse method's comments.
					//       But for the serial transport, it's all we have.
					// Now expect count entries of the following structure
					for (int i = 0; i < count; i++)
					{
						// ID (1 byte)
						// Length (1 byte)
						// Value (length bytes)
						if (received.Length < responseLength + 2)
						{
							responseLength = -1;
							break;
						}
						responseLength += 2 + received[responseLength + 1];
					}
					break;
				default:
					// The client sends no other functions, so the response cannot belong to the request
					throw new ModbusException(
						ModbusError.FunctionCodeMismatch,
						$"Response function code ({functionCode}) is not supported.");
			}
		}
		else
		{
			// Error response
			responseLength = 3;
		}
		return responseLength;
	}

	public void Close()
	{
		var localSerialPort = serialPort;
		if (localSerialPort != null)
		{
			localSerialPort.Close();
			localSerialPort.Dispose();
			serialPort = null;
			logger?.LogDebug("Connection closed");

			try
			{
				rs485?.Dispose();
			}
			catch (Exception ex)
			{
				logger?.LogWarning(ex, "Serial driver state could not be reset.");
			}
		}
	}

	/// <summary>
	/// Creates an RTU message frame from a request body by appending its CRC.
	/// </summary>
	internal static ReadOnlyMemory<byte> MakeMessageFrame(ReadOnlySpan<byte> requestBody)
	{
		byte[] bytes = new byte[requestBody.Length + 2];
		requestBody.CopyTo(bytes);
		ushort crc = Crc16.ComputeChecksum(bytes.AsSpan(0, requestBody.Length));
		// CRC bytes are little-endian
		bytes[requestBody.Length + 0] = (byte)(crc & 0xff);
		bytes[requestBody.Length + 1] = (byte)(crc >> 8);
		return bytes;
	}

	/// <summary>
	/// Checks the CRC of a received response frame and returns its body.
	/// </summary>
	/// <param name="received">The bytes received so far, starting with the device ID.</param>
	/// <param name="responseLength">The length of the response body without the CRC, from
	///   <see cref="GetResponseBodyLength"/>.</param>
	/// <param name="logger">The logger instance.</param>
	/// <returns>The response body without the CRC.</returns>
	/// <remarks>
	/// Bytes received after the CRC, such as line noise or the start of other traffic, belong to no
	/// response and are ignored.
	/// </remarks>
	/// <exception cref="ModbusException">With <see cref="ModbusError.CrcMismatch"/>.</exception>
	internal static ReadOnlySpan<byte> ExtractResponseBody(
		ReadOnlySpan<byte> received,
		int responseLength,
		ILogger? logger)
	{
		if (received.Length > responseLength + 2 && logger?.IsEnabled(LogLevel.Debug) == true)
			logger?.LogDebug(
				"Ignoring {IgnoredLength} bytes received after the response",
				received.Length - responseLength - 2);
		var responseBody = received[..responseLength];
		// CRC bytes are little-endian
		ushort crc = (ushort)(received[responseLength + 1] << 8 | received[responseLength]);
		ushort computedCrc = Crc16.ComputeChecksum(responseBody);
		if (crc != computedCrc)
		{
			if (logger?.IsEnabled(LogLevel.Trace) == true)
				logger?.LogTrace(
					"Data CRC: {Crc}, computed CRC: {ComputedCrc}",
					$"0x{crc:x4}",
					$"0x{computedCrc:x4}");
			throw new ModbusException(ModbusError.CrcMismatch);
		}
		return responseBody;
	}

	public long GetBusyTimeUs()
	{
		long busyTimeUs = loadBusyTimeUs;
		loadBusyTimeUs = 0;
		return busyTimeUs;
	}
}
