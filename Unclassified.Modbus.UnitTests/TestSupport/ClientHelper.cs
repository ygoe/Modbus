using Microsoft.Extensions.Logging;

namespace Unclassified.Modbus.UnitTests.TestSupport;

/// <summary>
/// Creates clients for a <see cref="FakeConnection"/> and the request and response bodies that
/// pass through it.
/// </summary>
internal static class ClientHelper
{
	#region Public methods

	/// <summary>
	/// Creates a client for the fake connection without retry delays.
	/// </summary>
	public static ModbusClient CreateClient(
		FakeConnection connection,
		int retryCount = 0,
		int maxRequestLength = 0,
		int allowedRequestWaste = 0,
		TimeSpan? idleTimeout = null,
		TimeSpan? responseTimeout = null,
		bool ignoreDeviceIdMismatch = false,
		ILogger? logger = null)
	{
		return new ModbusClient(connection, logger)
		{
			ResponseTimeout = responseTimeout ?? TimeSpan.FromSeconds(2),
			RetryCount = retryCount,
			MaxRequestLength = maxRequestLength,
			AllowedRequestWaste = allowedRequestWaste,
			IgnoreDeviceIdMismatch = ignoreDeviceIdMismatch,
			IdleTimeout = idleTimeout ?? TimeSpan.FromSeconds(7),
			BusyRetryDelay = TimeSpan.Zero,
			ExceptionRetryDelay = TimeSpan.Zero
		};
	}

	/// <summary>
	/// Returns the start address and count of a read or multiple write request body.
	/// </summary>
	public static (int StartAddress, int Count) GetStartAndCount(byte[] request) =>
		(request[2] << 8 | request[3], request[4] << 8 | request[5]);

	/// <summary>
	/// Returns the start addresses and counts of all requests sent through the connection.
	/// </summary>
	public static (int StartAddress, int Count)[] GetStartAndCounts(FakeConnection connection) =>
		[.. connection.Requests.Select(GetStartAndCount)];

	/// <summary>
	/// Creates the response body to a register read request with values that equal their
	/// addresses.
	/// </summary>
	/// <param name="request">The request body.</param>
	/// <param name="maxCount">The maximum number of registers to return.</param>
	/// <returns>The response body.</returns>
	public static byte[] MakeRegisterReadResponse(byte[] request, int maxCount = int.MaxValue)
	{
		(int startAddress, int count) = GetStartAndCount(request);
		count = Math.Min(count, maxCount);
		byte[] response = new byte[3 + count * 2];
		response[0] = request[0];
		response[1] = request[1];
		response[2] = (byte)(count * 2);
		for (int i = 0; i < count; i++)
		{
			response[3 + i * 2] = (byte)((startAddress + i) >> 8);
			response[3 + i * 2 + 1] = (byte)((startAddress + i) & 0xff);
		}
		return response;
	}

	#endregion Public methods
}
