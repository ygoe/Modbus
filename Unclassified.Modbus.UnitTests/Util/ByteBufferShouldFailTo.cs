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

		await Assert.ThrowsAsync<OperationCanceledException>(
			() => task.WaitAsync(completionTimeout, TestContext.CancellationToken));
	}

	#endregion Asynchronous methods

	#region Properties

	/// <summary>
	/// Gets or sets the context of the current test.
	/// </summary>
	public TestContext TestContext { get; set; }

	#endregion Properties
}
