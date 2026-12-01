using Unclassified.Modbus.Util;

namespace Unclassified.Modbus.UnitTests.Util;

/// <summary>
/// Shows how <see cref="ByteBuffer"/> ends waiting operations that cannot complete.
/// </summary>
[TestClass]
public class ByteBufferShouldFailTo
{
	#region Private data

	/// <summary>
	/// The maximum time to wait for an asynchronous operation that is expected to complete.
	/// </summary>
	private static readonly TimeSpan completionTimeout = TimeSpan.FromSeconds(5);

	#endregion Private data

	#region Asynchronous methods

	/// <summary>
	/// Checks that a waiting dequeue operation can be cancelled.
	/// </summary>
	[TestMethod]
	public async Task DequeueWhenCancelled()
	{
		var buffer = new ByteBuffer();
		using var cts = new CancellationTokenSource();
		var task = buffer.DequeueAsync(1, cts.Token);

		cts.Cancel();

		await Assert.ThrowsExactlyAsync<OperationCanceledException>(
			() => task.WaitAsync(completionTimeout, TestContext.CancellationToken));
	}

	/// <summary>
	/// Checks that a waiting dequeue operation into an existing array can be cancelled and leaves
	/// the array unchanged.
	/// </summary>
	[TestMethod]
	public async Task DequeueIntoBufferWhenCancelled()
	{
		var buffer = new ByteBuffer();
		buffer.Enqueue([1]);
		byte[] data = new byte[2];
		using var cts = new CancellationTokenSource();
		var task = buffer.DequeueAsync(data, 0, 2, cts.Token);

		cts.Cancel();

		await Assert.ThrowsExactlyAsync<OperationCanceledException>(
			() => task.WaitAsync(completionTimeout, TestContext.CancellationToken));
		CollectionAssert.AreEqual(new byte[] { 0, 0 }, data);
		Assert.AreEqual(1, buffer.Count);
	}

	/// <summary>
	/// Checks that waiting for data can be cancelled.
	/// </summary>
	[TestMethod]
	public async Task WaitWhenCancelled()
	{
		var buffer = new ByteBuffer();
		using var cts = new CancellationTokenSource();
		var task = buffer.WaitAsync(cts.Token);

		cts.Cancel();

		await Assert.ThrowsExactlyAsync<OperationCanceledException>(
			() => task.WaitAsync(completionTimeout, TestContext.CancellationToken));
	}

	#endregion Asynchronous methods

	#region Capacity

	/// <summary>
	/// Checks that the capacity cannot be set below the number of contained bytes, and that the
	/// bytes are kept.
	/// </summary>
	[TestMethod]
	public void SetCapacityBelowCount()
	{
		var buffer = new ByteBuffer();
		buffer.Enqueue([1, 2, 3]);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => buffer.SetCapacity(2));

		CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, buffer.Buffer);
	}

	#endregion Capacity

	#region Properties

	/// <summary>
	/// Gets or sets the context of the current test.
	/// </summary>
	public TestContext TestContext { get; set; }

	#endregion Properties
}
