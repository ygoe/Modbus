using Unclassified.Modbus.Util;

namespace Unclassified.Modbus.UnitTests.Util;

/// <summary>
/// Shows how <see cref="ByteBuffer"/> queues bytes and waits for them.
/// </summary>
[TestClass]
public class ByteBufferShould
{
	#region Private data

	/// <summary>
	/// The maximum time to wait for an asynchronous operation that is expected to complete.
	/// </summary>
	private static readonly TimeSpan completionTimeout = TimeSpan.FromSeconds(5);

	#endregion Private data

	#region Synchronous methods

	/// <summary>
	/// Checks that bytes are dequeued in the order they were enqueued.
	/// </summary>
	[TestMethod]
	public void DequeueFirstInFirstOut()
	{
		var buffer = new ByteBuffer();
		buffer.Enqueue([1, 2, 3]);
		buffer.Enqueue([4, 5]);

		Assert.AreEqual(5, buffer.Count);
		CollectionAssert.AreEqual(new byte[] { 1, 2 }, buffer.Dequeue(2));
		CollectionAssert.AreEqual(new byte[] { 3, 4, 5 }, buffer.Dequeue(10));
		Assert.AreEqual(0, buffer.Count);
	}

	/// <summary>
	/// Checks that data wrapping around the end of the internal buffer stays in order.
	/// </summary>
	[TestMethod]
	public void KeepOrderWhenWrappingAround()
	{
		var buffer = new ByteBuffer(4);
		buffer.Enqueue([1, 2, 3]);
		buffer.Dequeue(2);
		buffer.Enqueue([4, 5, 6]);

		Assert.AreEqual(4, buffer.Capacity);
		CollectionAssert.AreEqual(new byte[] { 3, 4, 5, 6 }, buffer.Buffer);
		CollectionAssert.AreEqual(new byte[] { 3, 4, 5, 6 }, buffer.Dequeue(4));
	}

	/// <summary>
	/// Checks that the buffer grows when more data is enqueued than it can hold.
	/// </summary>
	[TestMethod]
	public void GrowCapacity()
	{
		var buffer = new ByteBuffer(4);
		buffer.Enqueue([1, 2, 3]);
		buffer.Dequeue(1);
		buffer.Enqueue([4, 5, 6, 7, 8]);

		Assert.IsGreaterThanOrEqualTo(7, buffer.Capacity);
		CollectionAssert.AreEqual(new byte[] { 2, 3, 4, 5, 6, 7, 8 }, buffer.Dequeue(7));
	}

	/// <summary>
	/// Checks that bytes are appended in order after data that already wraps around the end of
	/// the internal buffer.
	/// </summary>
	[TestMethod]
	public void AppendAfterWrappedData()
	{
		var buffer = CreateWrappedBuffer();

		buffer.Enqueue([7]);

		Assert.AreEqual(8, buffer.Capacity);
		CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4, 5, 6, 7 }, buffer.Dequeue(7));
	}

	/// <summary>
	/// Checks that the buffer grows and keeps the order when its data wraps around the end of the
	/// internal buffer.
	/// </summary>
	[TestMethod]
	public void GrowCapacityWhileWrapped()
	{
		var buffer = CreateWrappedBuffer();

		buffer.Enqueue([7, 8, 9]);

		Assert.IsGreaterThanOrEqualTo(9, buffer.Capacity);
		CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }, buffer.Dequeue(9));
	}

	/// <summary>
	/// Checks that peeking returns the bytes in order across the end of the internal buffer.
	/// </summary>
	[TestMethod]
	public void PeekAcrossWrap()
	{
		var buffer = CreateWrappedBuffer();

		byte[] bytes = buffer.Peek(6);

		CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4, 5, 6 }, bytes);
		Assert.AreEqual(6, buffer.Count);
	}

	/// <summary>
	/// Checks that the capacity is reduced to the remaining bytes on dequeue only if automatic
	/// trimming is enabled.
	/// </summary>
	[TestMethod]
	[DataRow(true, 5)]
	[DataRow(false, 20)]
	public void TrimCapacityOnDequeueWithAutoTrim(bool isAutoTrim, int expectedCapacity)
	{
		var buffer = new ByteBuffer(4) { AutoTrim = isAutoTrim };
		buffer.Enqueue([.. Enumerable.Range(0, 20).Select(i => (byte)i)]);

		buffer.Dequeue(15);

		Assert.AreEqual(expectedCapacity, buffer.Capacity);
		CollectionAssert.AreEqual(new byte[] { 15, 16, 17, 18, 19 }, buffer.Buffer);
	}

	/// <summary>
	/// Checks that automatic trimming keeps the minimum capacity.
	/// </summary>
	[TestMethod]
	public void KeepMinCapacityWhenTrimming()
	{
		var buffer = new ByteBuffer(4);
		buffer.Enqueue([.. Enumerable.Range(0, 20).Select(i => (byte)i)]);

		buffer.Dequeue(19);

		Assert.AreEqual(4, buffer.Capacity);
		CollectionAssert.AreEqual(new byte[] { 19 }, buffer.Buffer);
	}

	/// <summary>
	/// Checks that excess capacity is removed only if the bytes use less than 90 percent of it.
	/// </summary>
	[TestMethod]
	[DataRow(3, 3)]
	[DataRow(9, 10)]
	public void TrimExcessCapacity(int count, int expectedCapacity)
	{
		var buffer = new ByteBuffer(10);
		buffer.Enqueue(new byte[count]);

		buffer.TrimExcess();

		Assert.AreEqual(expectedCapacity, buffer.Capacity);
		Assert.AreEqual(count, buffer.Count);
	}

	/// <summary>
	/// Checks that peeking does not remove the bytes.
	/// </summary>
	[TestMethod]
	public void KeepBytesWhenPeeking()
	{
		var buffer = new ByteBuffer();
		buffer.Enqueue([1, 2, 3]);

		CollectionAssert.AreEqual(new byte[] { 1, 2 }, buffer.Peek(2));
		Assert.AreEqual(3, buffer.Count);
	}

	/// <summary>
	/// Checks that the buffer is empty after clearing it.
	/// </summary>
	[TestMethod]
	public void RemoveAllBytesWhenCleared()
	{
		var buffer = new ByteBuffer();
		buffer.Enqueue([1, 2, 3]);
		buffer.Clear();

		Assert.AreEqual(0, buffer.Count);
		Assert.IsEmpty(buffer.Dequeue(1));
	}

	#endregion Synchronous methods

	#region Asynchronous methods

	/// <summary>
	/// Checks that dequeuing into a new array waits until enough bytes are available.
	/// </summary>
	[TestMethod]
	public async Task WaitForCountWhenDequeuing()
	{
		var buffer = new ByteBuffer();
		buffer.Enqueue([1]);
		var task = buffer.DequeueAsync(3, TestContext.CancellationToken);
		Assert.IsFalse(task.IsCompleted);

		buffer.Enqueue([2, 3, 4]);

		CollectionAssert.AreEqual(
			new byte[] { 1, 2, 3 },
			await task.WaitAsync(completionTimeout, TestContext.CancellationToken));
		Assert.AreEqual(1, buffer.Count);
	}

	/// <summary>
	/// Checks that dequeuing into an existing array completes once enough bytes are available.
	/// </summary>
	[TestMethod]
	public async Task WaitForCountWhenDequeuingIntoBuffer()
	{
		var buffer = new ByteBuffer();
		byte[] data = new byte[5];
		var task = buffer.DequeueAsync(data, 1, 3, TestContext.CancellationToken);
		Assert.IsFalse(task.IsCompleted);

		buffer.Enqueue([1, 2, 3, 4]);

		await task.WaitAsync(completionTimeout, TestContext.CancellationToken);
		CollectionAssert.AreEqual(new byte[] { 0, 1, 2, 3, 0 }, data);
		Assert.AreEqual(1, buffer.Count);
	}

	/// <summary>
	/// Checks that dequeuing into an existing array completes immediately if enough bytes are
	/// available and dequeues them only once.
	/// </summary>
	[TestMethod]
	public async Task DequeueAvailableDataIntoBufferOnce()
	{
		var buffer = new ByteBuffer();
		buffer.Enqueue([1, 2, 3, 4, 5, 6]);
		byte[] data = new byte[2];

		await buffer.DequeueAsync(data, 0, 2, TestContext.CancellationToken)
			.WaitAsync(completionTimeout, TestContext.CancellationToken);

		CollectionAssert.AreEqual(new byte[] { 1, 2 }, data);
		Assert.AreEqual(4, buffer.Count);
	}

	/// <summary>
	/// Checks that waiting for data completes when data is enqueued.
	/// </summary>
	[TestMethod]
	public async Task CompleteWaitWhenDataIsEnqueued()
	{
		var buffer = new ByteBuffer();
		var task = buffer.WaitAsync(TestContext.CancellationToken);
		Assert.IsFalse(task.IsCompleted);

		buffer.Enqueue([1]);

		await task.WaitAsync(completionTimeout, TestContext.CancellationToken);
		Assert.AreEqual(1, buffer.Count);
	}

	#endregion Asynchronous methods

	#region Helper methods

	/// <summary>
	/// Creates a buffer with the capacity 8 that contains the bytes 1 to 6, of which 1 to 4 are at
	/// the end of the internal buffer and 5 and 6 at its start.
	/// </summary>
	private static ByteBuffer CreateWrappedBuffer()
	{
		var buffer = new ByteBuffer(8);
		buffer.Enqueue([0, 0, 0, 0, 1, 2]);
		buffer.Dequeue(4);
		buffer.Enqueue([3, 4, 5, 6]);
		return buffer;
	}

	#endregion Helper methods

	#region Properties

	/// <summary>
	/// Gets or sets the context of the current test.
	/// </summary>
	public TestContext TestContext { get; set; }

	#endregion Properties
}
