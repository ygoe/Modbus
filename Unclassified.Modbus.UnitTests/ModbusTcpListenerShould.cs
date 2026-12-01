using System.Net;
using System.Net.Sockets;
using static Unclassified.Modbus.UnitTests.TestSupport.TcpHelper;

namespace Unclassified.Modbus.UnitTests;

/// <summary>
/// Shows how <see cref="ModbusTcpListener"/> starts and stops.
/// </summary>
[TestClass]
public class ModbusTcpListenerShould
{
	#region Private data

	/// <summary>
	/// The maximum time to wait for the listener to stop.
	/// </summary>
	private static readonly TimeSpan stopTimeout = TimeSpan.FromSeconds(5);

	#endregion Private data

	#region Listener lifecycle

	/// <summary>
	/// Checks that an available port is used and provided if the port is 0.
	/// </summary>
	[TestMethod]
	public async Task ProvideLocalEndPointOfAvailablePort()
	{
		using var listener = await StartListener(new MemoryRequestHandler());
		var localEndPoint = listener.LocalEndPoint;
		await listener.StopAsync(CancellationToken.None).WaitAsync(stopTimeout, TestContext.CancellationToken);

		Assert.IsNotNull(localEndPoint);
		Assert.AreNotEqual(0, localEndPoint.Port);
		Assert.AreEqual(IPAddress.IPv6Loopback, localEndPoint.Address);
		Assert.IsNull(listener.LocalEndPoint);
	}

	/// <summary>
	/// Checks that the listener accepts connections on an IPv4 address.
	/// </summary>
	[TestMethod]
	public async Task AcceptConnectionsOnIPv4Address()
	{
		var handler = new MemoryRequestHandler();
		handler.HoldingRegisters[0] = 0x1234;
		using var listener = await StartListener(handler, address: IPAddress.Loopback);
		int port = listener.LocalEndPoint!.Port;
		var connectionFactory = new ModbusTcpConnectionFactory("127.0.0.1", port, false);
		ModbusCollection objects;
		using (var client = new ModbusClient(connectionFactory, null))
		{
			objects = await client.Read(
				ModbusObjectType.HoldingRegister, 1, new ModbusRange(0), TestContext.CancellationToken);
		}
		using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(1));
		await listener.StopAsync(cts.Token).WaitAsync(stopTimeout, TestContext.CancellationToken);

		Assert.AreEqual((ushort)0x1234, objects.GetUInt16(0));
	}

	/// <summary>
	/// Checks that the socket is configured before it is bound, on every start.
	/// </summary>
	[TestMethod]
	public async Task ConfigureSocketBeforeBind()
	{
		var sockets = new List<Socket>();
		var boundStates = new List<bool>();
		using var listener = new ModbusTcpListener(new MemoryRequestHandler(), null)
		{
			IPAddress = IPAddress.IPv6Loopback,
			Port = 0,
			ConfigureSocket = socket =>
			{
				boundStates.Add(socket.IsBound);
				socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
				sockets.Add(socket);
			}
		};
		var reuseStates = new List<bool>();
		for (int i = 0; i < 2; i++)
		{
			await listener.StartAsync(CancellationToken.None);
			Assert.IsNotNull(listener.LocalEndPoint);
			object? reuse = sockets[^1].GetSocketOption(
				SocketOptionLevel.Socket, SocketOptionName.ReuseAddress);
			reuseStates.Add(reuse is int value && value != 0);
			await listener.StopAsync(CancellationToken.None)
				.WaitAsync(stopTimeout, TestContext.CancellationToken);
		}

		Assert.HasCount(2, sockets);
		CollectionAssert.AreEqual(new[] { false, false }, boundStates);
		CollectionAssert.AreEqual(new[] { true, true }, reuseStates);
	}

	/// <summary>
	/// Checks that a failing socket configuration does not leave the listener running.
	/// </summary>
	[TestMethod]
	public async Task StartAgainAfterSocketConfigurationFailed()
	{
		using var listener = new ModbusTcpListener(new MemoryRequestHandler(), null)
		{
			IPAddress = IPAddress.IPv6Loopback,
			Port = 0,
			ConfigureSocket = _ => throw new InvalidOperationException("Test")
		};
		await Assert.ThrowsExactlyAsync<InvalidOperationException>(
			() => listener.StartAsync(CancellationToken.None));
		Assert.IsNull(listener.LocalEndPoint);

		listener.ConfigureSocket = null;
		await listener.StartAsync(CancellationToken.None);
		Assert.IsNotNull(listener.LocalEndPoint);
		await listener.StopAsync(CancellationToken.None).WaitAsync(stopTimeout, TestContext.CancellationToken);
	}

	/// <summary>
	/// Checks that the listener can be stopped right after starting it, before it accepts
	/// connections.
	/// </summary>
	[TestMethod]
	public async Task StopImmediatelyAfterStart()
	{
		for (int i = 0; i < 10; i++)
		{
			using var listener = await StartListener(new MemoryRequestHandler());
			await listener.StopAsync(CancellationToken.None)
				.WaitAsync(stopTimeout, TestContext.CancellationToken);
		}
	}

	/// <summary>
	/// Checks that stopping a stopped listener has no effect.
	/// </summary>
	[TestMethod]
	public async Task StopTwice()
	{
		using var listener = await StartListener(new MemoryRequestHandler());

		await listener.StopAsync(CancellationToken.None).WaitAsync(stopTimeout, TestContext.CancellationToken);
		await listener.StopAsync(CancellationToken.None).WaitAsync(stopTimeout, TestContext.CancellationToken);

		Assert.IsNull(listener.LocalEndPoint);
	}

	/// <summary>
	/// Checks that a disposed listener accepts no more connections.
	/// </summary>
	[TestMethod]
	public async Task StopAcceptingConnectionsWhenDisposed()
	{
		var listener = await StartListener(new MemoryRequestHandler());
		int port = listener.LocalEndPoint!.Port;

		listener.Dispose();

		using var tcpClient = new TcpClient(AddressFamily.InterNetworkV6);
		await Assert.ThrowsExactlyAsync<SocketException>(
			() => tcpClient.ConnectAsync(IPAddress.IPv6Loopback, port, TestContext.CancellationToken).AsTask());
	}

	#endregion Listener lifecycle

	#region Properties

	/// <summary>
	/// Gets or sets the context of the current test.
	/// </summary>
	public TestContext TestContext { get; set; }

	#endregion Properties
}
