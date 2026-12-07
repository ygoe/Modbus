using System.Net;
using static Unclassified.Modbus.UnitTests.TestSupport.TcpHelper;

namespace Unclassified.Modbus.UnitTests;

/// <summary>
/// Shows how <see cref="ModbusTcpListener"/> rejects starting and stopping in an invalid state or
/// with an invalid port.
/// </summary>
[TestClass]
public class ModbusTcpListenerShouldFailTo
{
	/// <summary>
	/// Gets or sets the context of the current test.
	/// </summary>
	public TestContext TestContext { get; set; }

	/// <summary>
	/// Checks that a running listener cannot be started again.
	/// </summary>
	[TestMethod]
	public async Task StartRunningListener()
	{
		using var listener = await StartListener(new MemoryRequestHandler());
		try
		{
			await Assert.ThrowsExactlyAsync<InvalidOperationException>(
				() => listener.StartAsync(CancellationToken.None));
		}
		finally
		{
			await listener.StopAsync(CancellationToken.None)
				.WaitAsync(NetworkTimeout, TestContext.CancellationToken);
		}
	}

	/// <summary>
	/// Checks that a listener that was never started cannot be stopped.
	/// </summary>
	[TestMethod]
	public async Task StopListenerNotStarted()
	{
		using var listener = new ModbusTcpListener(new MemoryRequestHandler(), null);

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(
			() => listener.StopAsync(CancellationToken.None));
	}

	/// <summary>
	/// Checks that a port outside the valid range is rejected without starting.
	/// </summary>
	[TestMethod]
	[DataRow(-1)]
	[DataRow(65536)]
	public async Task StartWithInvalidPort(int port)
	{
		using var listener = new ModbusTcpListener(new MemoryRequestHandler(), null)
		{
			IPAddress = IPAddress.IPv6Loopback,
			Port = port
		};

		var ex = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
			() => listener.StartAsync(CancellationToken.None));

		Assert.AreEqual(nameof(ModbusTcpListener.Port), ex.ParamName);
		Assert.AreEqual(port, ex.ActualValue);
		Assert.StartsWith("The port number is not in the valid range.", ex.Message);
		Assert.IsNull(listener.LocalEndPoint);
	}
}
