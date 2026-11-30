namespace Unclassified.Modbus;

/// <summary>
/// Defines a range of Modbus objects to retrieve.
/// </summary>
public readonly struct ModbusRange
{
	#region Constructors

	/// <summary>
	/// Initializes a new instance of the <see cref="ModbusRange"/> class for a single address.
	/// </summary>
	/// <param name="address">The address that the range covers.</param>
	public ModbusRange(ushort address)
	{
		StartAddress = address;
		EndAddress = address;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ModbusRange"/> class for an address range.
	/// </summary>
	/// <param name="startAddress">The address of the first object.</param>
	/// <param name="endAddress">The address of the last object.</param>
	public ModbusRange(ushort startAddress, ushort endAddress)
	{
		if (endAddress < startAddress)
			throw new ArgumentException(
				$"The end address ({endAddress}) must not be smaller than the start address ({startAddress}).");

		StartAddress = startAddress;
		EndAddress = endAddress;
	}

	#endregion Constructors

	#region Properties

	/// <summary>
	/// Gets or sets the address of the first object.
	/// </summary>
	public ushort StartAddress { get; }

	/// <summary>
	/// Gets or sets the address of the last object.
	/// </summary>
	public ushort EndAddress { get; }

	/// <summary>
	/// Gets the number of objects.
	/// </summary>
	public int Length => EndAddress - StartAddress + 1;

	#endregion Properties

	#region Public methods

	/// <summary>
	/// Creates a subrange of the current range with a different start address.
	/// </summary>
	/// <param name="offset">The offset to the current start address.</param>
	/// <returns>The subrange instance.</returns>
	public ModbusRange Subrange(int offset) => new((ushort)(StartAddress + offset), EndAddress);

	/// <summary>
	/// Returns a string representation of the range.
	/// </summary>
	/// <returns></returns>
	public override string ToString()
	{
		if (StartAddress == EndAddress)
			return $"{StartAddress}";
		return $"{StartAddress}-{EndAddress}";
	}

	#endregion Public methods

	#region Instance creation methods

	/// <summary>
	/// Creates a new <see cref="ModbusRange"/> for 16-bit integer values.
	/// </summary>
	/// <param name="startAddress">The address of the first object.</param>
	/// <param name="count">The number of 16-bit integer values to cover.</param>
	/// <returns>The <see cref="ModbusRange"/> instance.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The <paramref name="count"/> is less than 1 or
	///   the values do not fit into the address space.</exception>
	public static ModbusRange ForInt16(ushort startAddress, int count) =>
		ForObjectCount(startAddress, count, nameof(count));

	/// <summary>
	/// Creates a new <see cref="ModbusRange"/> for 32-bit integer values.
	/// </summary>
	/// <param name="startAddress">The address of the first object.</param>
	/// <param name="count">The number of 32-bit integer values to cover.</param>
	/// <returns>The <see cref="ModbusRange"/> instance.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The <paramref name="count"/> is less than 1 or
	///   the values do not fit into the address space.</exception>
	public static ModbusRange ForInt32(ushort startAddress, int count) =>
		ForObjectCount(startAddress, count * 2L, nameof(count));

	/// <summary>
	/// Creates a new <see cref="ModbusRange"/> for 64-bit integer values.
	/// </summary>
	/// <param name="startAddress">The address of the first object.</param>
	/// <param name="count">The number of 64-bit integer values to cover.</param>
	/// <returns>The <see cref="ModbusRange"/> instance.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The <paramref name="count"/> is less than 1 or
	///   the values do not fit into the address space.</exception>
	public static ModbusRange ForInt64(ushort startAddress, int count) =>
		ForObjectCount(startAddress, count * 4L, nameof(count));

	/// <summary>
	/// Creates a new <see cref="ModbusRange"/> for single precision floating point values.
	/// </summary>
	/// <param name="startAddress">The address of the first object.</param>
	/// <param name="count">The number of single precision floating point values to cover.</param>
	/// <returns>The <see cref="ModbusRange"/> instance.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The <paramref name="count"/> is less than 1 or
	///   the values do not fit into the address space.</exception>
	public static ModbusRange ForSingle(ushort startAddress, int count) =>
		ForObjectCount(startAddress, count * 2L, nameof(count));

	/// <summary>
	/// Creates a new <see cref="ModbusRange"/> for double precision floating point values.
	/// </summary>
	/// <param name="startAddress">The address of the first object.</param>
	/// <param name="count">The number of double precision floating point values to cover.</param>
	/// <returns>The <see cref="ModbusRange"/> instance.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The <paramref name="count"/> is less than 1 or
	///   the values do not fit into the address space.</exception>
	public static ModbusRange ForDouble(ushort startAddress, int count) =>
		ForObjectCount(startAddress, count * 4L, nameof(count));

	/// <summary>
	/// Creates a new <see cref="ModbusRange"/> for a single-byte character string value.
	/// </summary>
	/// <param name="startAddress">The address of the first object.</param>
	/// <param name="length">The length of the string to cover.</param>
	/// <returns>The <see cref="ModbusRange"/> instance.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The <paramref name="length"/> is less than 1 or
	///   the string does not fit into the address space.</exception>
	public static ModbusRange ForString8(ushort startAddress, int length) =>
		ForObjectCount(startAddress, (length + 1L) / 2, nameof(length));

	/// <summary>
	/// Creates a new <see cref="ModbusRange"/> for a double-byte character string value.
	/// </summary>
	/// <param name="startAddress">The address of the first object.</param>
	/// <param name="length">The length of the string to cover.</param>
	/// <returns>The <see cref="ModbusRange"/> instance.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The <paramref name="length"/> is less than 1 or
	///   the string does not fit into the address space.</exception>
	public static ModbusRange ForString16(ushort startAddress, int length) =>
		ForObjectCount(startAddress, length, nameof(length));

	/// <summary>
	/// Creates a new <see cref="ModbusRange"/> for a number of objects.
	/// </summary>
	/// <param name="startAddress">The address of the first object.</param>
	/// <param name="objectCount">The number of objects to cover.</param>
	/// <param name="paramName">The name of the caller's parameter that the count is derived from.</param>
	/// <returns>The <see cref="ModbusRange"/> instance.</returns>
	private static ModbusRange ForObjectCount(ushort startAddress, long objectCount, string paramName)
	{
		if (objectCount < 1 || startAddress + objectCount - 1 > ushort.MaxValue)
			throw new ArgumentOutOfRangeException(
				paramName,
				$"{objectCount} objects starting at address {startAddress} do not fit into the address space.");
		return new(startAddress, (ushort)(startAddress + objectCount - 1));
	}

	#endregion Instance creation methods

	#region Range combining

	/// <summary>
	/// Combines multiple ranges into a minimum number of ranges by merging overlapping and adjacent
	/// ranges, splitting them at the maximum length and filling smaller gaps.
	/// </summary>
	/// <param name="ranges">The requested ranges.</param>
	/// <param name="maxLength">The maximum length of a single range, or 0 for no limit.</param>
	/// <param name="allowedWaste">The maximum allowed objects to add to merge ranges.</param>
	/// <returns>A set of ranges to request from the server, sorted by address and without
	///   overlaps.</returns>
	/// <remarks>
	/// Every resulting range starts and ends at a requested address. A gap is only filled where
	/// that saves a range, so that no objects are requested in vain.
	/// </remarks>
	public static IList<ModbusRange> Combine(IEnumerable<ModbusRange> ranges, int maxLength, int allowedWaste)
	{
		if (maxLength <= 0)
			maxLength = 0x10000;   // Whole address space

		var combiner = new RangeCombiner(MergeOverlappingRanges(ranges), maxLength, allowedWaste);
		return combiner.Combine();
	}

	/// <summary>
	/// Merges overlapping and adjacent ranges.
	/// </summary>
	/// <param name="ranges">The ranges to merge.</param>
	/// <returns>The merged ranges, sorted by address, with a gap between each two of them.</returns>
	private static List<ModbusRange> MergeOverlappingRanges(IEnumerable<ModbusRange> ranges)
	{
		var mergedRanges = new List<ModbusRange>();
		foreach (var range in ranges.OrderBy(r => r.StartAddress))
		{
			if (mergedRanges.Count > 0 && range.StartAddress <= mergedRanges[^1].EndAddress + 1)
			{
				if (range.EndAddress > mergedRanges[^1].EndAddress)
					mergedRanges[^1] = new(mergedRanges[^1].StartAddress, range.EndAddress);
			}
			else
			{
				mergedRanges.Add(range);
			}
		}
		return mergedRanges;
	}

	/// <summary>
	/// Plans the requests that cover a set of merged ranges.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Each request starts at the first address that is not covered yet and extends as far as the
	/// maximum length allows, across gaps within the allowed waste. Extending as far as possible
	/// gives the minimum number of requests, but it may fill gaps that save no request. So a gap is
	/// only filled if stopping before it would need more requests in total.
	/// </para>
	/// <para>
	/// The number of requests from each start address is cached, as the decision for each gap
	/// looks at the requests after it.
	/// </para>
	/// </remarks>
	/// <param name="segments">The merged ranges, sorted by address, with a gap between each two of
	///   them.</param>
	/// <param name="maxLength">The maximum length of a single range.</param>
	/// <param name="allowedWaste">The maximum allowed objects to add to merge ranges.</param>
	private sealed class RangeCombiner(List<ModbusRange> segments, int maxLength, int allowedWaste)
	{
		/// <summary>
		/// The number of requests from a start address to the end, by start address.
		/// </summary>
		private readonly Dictionary<int, int> requestCounts = [];

		/// <summary>
		/// Returns the ranges to request.
		/// </summary>
		public List<ModbusRange> Combine()
		{
			var result = new List<ModbusRange>();
			Position? current = segments.Count > 0 ? new(0, segments[0].StartAddress) : null;
			while (current is Position start)
			{
				(int endAddress, current) = PlanRequest(start, isSavingRequired: true);
				result.Add(new((ushort)start.Address, (ushort)endAddress));
			}
			return result;
		}

		/// <summary>
		/// Plans a request from the <paramref name="start"/> position.
		/// </summary>
		/// <param name="start">The first address of the request.</param>
		/// <param name="isSavingRequired">true to fill a gap only if that saves a request, false to
		///   extend the request as far as possible.</param>
		/// <returns>The last address of the request, and the start of the next request or null if
		///   all addresses are covered.</returns>
		private (int EndAddress, Position? Next) PlanRequest(Position start, bool isSavingRequired)
		{
			int maxEndAddress = start.Address + maxLength - 1;
			int requestCount = isSavingRequired ? CountRequests(start) : 0;
			int index = start.Index;
			while (CanFillGapAfter(index, maxEndAddress) &&
				(!isSavingRequired ||
				CountRequests(new(index + 1, segments[index + 1].StartAddress)) >= requestCount))
			{
				index++;
			}

			int endAddress = Math.Min(segments[index].EndAddress, maxEndAddress);
			Position? next =
				endAddress < segments[index].EndAddress ? new(index, endAddress + 1) :
				index + 1 < segments.Count ? new(index + 1, segments[index + 1].StartAddress) :
				null;
			return (endAddress, next);
		}

		/// <summary>
		/// Returns a value indicating whether a request that reaches the end of a segment can extend
		/// across the gap into the next segment.
		/// </summary>
		/// <param name="index">The index of the segment.</param>
		/// <param name="maxEndAddress">The last address the request may cover.</param>
		private bool CanFillGapAfter(int index, int maxEndAddress) =>
			segments[index].EndAddress <= maxEndAddress &&
			index + 1 < segments.Count &&
			segments[index + 1].StartAddress - segments[index].EndAddress - 1 <= allowedWaste &&
			segments[index + 1].StartAddress <= maxEndAddress;

		/// <summary>
		/// Returns the minimum number of requests from the <paramref name="start"/> position to the
		/// end.
		/// </summary>
		private int CountRequests(Position start)
		{
			var uncountedStarts = new List<int>();
			int count = 0;
			Position? current = start;
			while (current is Position position)
			{
				if (requestCounts.TryGetValue(position.Address, out count))
					break;
				uncountedStarts.Add(position.Address);
				current = PlanRequest(position, isSavingRequired: false).Next;
			}
			for (int i = uncountedStarts.Count - 1; i >= 0; i--)
			{
				count++;
				requestCounts[uncountedStarts[i]] = count;
			}
			return count;
		}
	}

	/// <summary>
	/// An address in a segment of <see cref="RangeCombiner"/>.
	/// </summary>
	/// <param name="Index">The index of the segment that contains the address.</param>
	/// <param name="Address">The address.</param>
	private readonly record struct Position(int Index, int Address);

	#endregion Range combining

	#region Static helper functions

	/// <summary>
	/// Returns the maximum range length for read requests about the specified Modbus object type.
	/// </summary>
	/// <param name="objectType">The Modbus object type.</param>
	/// <returns>The maximum number of objects in a single read request.</returns>
	public static int GetMaxReadLength(ModbusObjectType objectType) => objectType switch
	{
		// Modbus Application Protocol Specification V1.1b3, sections 6.1 and 6.2: 0x07D0
		ModbusObjectType.Coil or ModbusObjectType.DiscreteInput => 2000,
		// Modbus Application Protocol Specification V1.1b3, sections 6.3 and 6.4: 0x007D
		ModbusObjectType.HoldingRegister or ModbusObjectType.InputRegister => 125,
		_ => throw new ArgumentException("Invalid object type.")
	};

	/// <summary>
	/// Returns the maximum range length for write requests about the specified Modbus object type.
	/// </summary>
	/// <param name="objectType">The Modbus object type. Only coils and holding registers can be
	///   written.</param>
	/// <returns>The maximum number of objects in a single write request.</returns>
	public static int GetMaxWriteLength(ModbusObjectType objectType) => objectType switch
	{
		// Modbus Application Protocol Specification V1.1b3, section 6.11: 0x07B0
		ModbusObjectType.Coil => 1968,
		// Modbus Application Protocol Specification V1.1b3, section 6.12: 0x007B
		ModbusObjectType.HoldingRegister => 123,
		_ => throw new ArgumentException("Invalid object type for writing.")
	};

	/// <summary>
	/// Returns the maximum range length for read and write requests about the specified Modbus
	/// object type.
	/// </summary>
	/// <param name="objectType">The Modbus object type.</param>
	/// <returns>The maximum number of objects in a single request.</returns>
	[Obsolete("Use GetMaxReadLength or GetMaxWriteLength instead.")]
	public static int GetMaxLength(ModbusObjectType objectType) => objectType switch
	{
		ModbusObjectType.Coil or ModbusObjectType.HoldingRegister => GetMaxWriteLength(objectType),
		_ => GetMaxReadLength(objectType)
	};

	#endregion Static helper functions
}
