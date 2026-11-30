namespace Unclassified.Modbus.UnitTests;

/// <summary>
/// Shows how <see cref="ModbusRange"/> describes, combines and limits address ranges.
/// </summary>
[TestClass]
public class ModbusRangeShould
{
	#region Construction and properties

	/// <summary>
	/// Checks that the length includes both the start and the end address, also for the whole
	/// address space.
	/// </summary>
	[TestMethod]
	[DataRow(7, 7, 1)]
	[DataRow(10, 12, 3)]
	[DataRow(0, 65535, 0x10000)]
	public void IncludeStartAndEndInLength(int startAddress, int endAddress, int expectedLength)
	{
		var range = new ModbusRange((ushort)startAddress, (ushort)endAddress);

		Assert.AreEqual(expectedLength, range.Length);
	}

	/// <summary>
	/// Checks that a subrange starts at the offset and keeps the end address, from the whole range
	/// to the last address.
	/// </summary>
	[TestMethod]
	[DataRow(0, 10)]
	[DataRow(3, 13)]
	[DataRow(10, 20)]
	public void KeepEndAddressInSubrange(int offset, int expectedStartAddress)
	{
		var subrange = new ModbusRange(10, 20).Subrange(offset);

		Assert.AreEqual(new ModbusRange((ushort)expectedStartAddress, 20), subrange);
	}

	/// <summary>
	/// Checks the string representation of single addresses and ranges.
	/// </summary>
	[TestMethod]
	public void FormatSingleAddressAndRange()
	{
		Assert.AreEqual("5", new ModbusRange(5).ToString());
		Assert.AreEqual("5-7", new ModbusRange(5, 7).ToString());
	}

	/// <summary>
	/// Checks that the data type factory methods cover the number of registers of each type.
	/// </summary>
	[TestMethod]
	public void CoverRegistersOfDataTypes()
	{
		Assert.AreEqual(new ModbusRange(100, 102), ModbusRange.ForInt16(100, 3));
		Assert.AreEqual(new ModbusRange(100, 105), ModbusRange.ForInt32(100, 3));
		Assert.AreEqual(new ModbusRange(0, 7), ModbusRange.ForInt64(0, 2));
		Assert.AreEqual(new ModbusRange(100, 105), ModbusRange.ForSingle(100, 3));
		Assert.AreEqual(new ModbusRange(0, 7), ModbusRange.ForDouble(0, 2));
		Assert.AreEqual(new ModbusRange(10, 12), ModbusRange.ForString8(10, 5));
		Assert.AreEqual(new ModbusRange(10, 11), ModbusRange.ForString8(10, 4));
		Assert.AreEqual(new ModbusRange(10, 14), ModbusRange.ForString16(10, 5));
	}

	/// <summary>
	/// Checks that the data type factory methods accept values that end at the last address.
	/// </summary>
	[TestMethod]
	public void CoverDataTypesEndingAtLastAddress()
	{
		Assert.AreEqual(new ModbusRange(65535, 65535), ModbusRange.ForInt16(65535, 1));
		Assert.AreEqual(new ModbusRange(65532, 65535), ModbusRange.ForInt64(65532, 1));
		Assert.AreEqual(new ModbusRange(65534, 65535), ModbusRange.ForString8(65534, 3));
	}

	#endregion Construction and properties

	#region Combine

	/// <summary>
	/// Checks that adjacent ranges are merged.
	/// </summary>
	[TestMethod]
	public void MergeAdjacentRanges()
	{
		AssertCombine([new(0, 4), new(5, 9)], 100, 0, [new(0, 9)]);
	}

	/// <summary>
	/// Checks that overlapping ranges are merged.
	/// </summary>
	[TestMethod]
	public void MergeOverlappingRanges()
	{
		AssertCombine([new(0, 6), new(4, 9)], 100, 0, [new(0, 9)]);
	}

	/// <summary>
	/// Checks that a range inside another range does not shorten it.
	/// </summary>
	[TestMethod]
	public void KeepOuterRangeOfContainedRange()
	{
		AssertCombine([new(0, 10), new(2, 5)], 100, 0, [new(0, 10)]);
	}

	/// <summary>
	/// Checks that of 2 ranges with the same start address, the longer one is kept.
	/// </summary>
	[TestMethod]
	public void KeepLongerRangeWithSameStartAddress()
	{
		AssertCombine([new(0, 5), new(0, 10)], 100, 0, [new(0, 10)]);
	}

	/// <summary>
	/// Checks that a maximum length of 0 merges ranges without limiting their length.
	/// </summary>
	[TestMethod]
	public void MergeWithoutSplittingWithoutMaxLength()
	{
		AssertCombine([new(5, 9), new(10, 3000)], 0, 0, [new(5, 3000)]);
	}

	/// <summary>
	/// Checks that the input order and duplicate ranges do not matter.
	/// </summary>
	[TestMethod]
	public void SortAndMergeUnsortedAndDuplicateRanges()
	{
		AssertCombine([new(10, 12), new(0, 2), new(10, 12)], 100, 0, [new(0, 2), new(10, 12)]);
	}

	/// <summary>
	/// Checks that a gap is filled if it is not larger than the allowed waste.
	/// </summary>
	[TestMethod]
	public void FillGapWithinAllowedWaste()
	{
		AssertCombine([new(0, 4), new(7, 9)], 100, 2, [new(0, 9)]);
	}

	/// <summary>
	/// Checks that a gap is kept if it is larger than the allowed waste.
	/// </summary>
	[TestMethod]
	public void KeepGapBeyondAllowedWaste()
	{
		AssertCombine([new(0, 4), new(7, 9)], 100, 1, [new(0, 4), new(7, 9)]);
	}

	/// <summary>
	/// Checks that a range longer than the maximum length is split into chunks.
	/// </summary>
	[TestMethod]
	public void SplitLongRange()
	{
		AssertCombine([new(0, 249)], 100, 0, [new(0, 99), new(100, 199), new(200, 249)]);
	}

	/// <summary>
	/// Checks that adjacent ranges are merged first and then split at the maximum length.
	/// </summary>
	[TestMethod]
	public void MergeAndSplitAdjacentRangesBeyondMaxLength()
	{
		AssertCombine([new(0, 79), new(80, 159)], 100, 0, [new(0, 99), new(100, 159)]);
	}

	/// <summary>
	/// Checks that a gap is not filled if the merged range would need an extra request anyway.
	/// </summary>
	[TestMethod]
	public void KeepGapCrossingMaxLength()
	{
		AssertCombine([new(0, 99), new(102, 110)], 100, 5, [new(0, 99), new(102, 110)]);
	}

	/// <summary>
	/// Checks that ranges at the end of the address space are handled.
	/// </summary>
	[TestMethod]
	public void MergeRangesAtEndOfAddressSpace()
	{
		AssertCombine([new(65530, 65532), new(65533, 65535)], 100, 0, [new(65530, 65535)]);
	}

	/// <summary>
	/// Checks that a range that covers the whole address space is split.
	/// </summary>
	[TestMethod]
	public void SplitWholeAddressSpace()
	{
		var ranges = ModbusRange.Combine([new ModbusRange(0, 65535)], 125, 0);

		Assert.HasCount(525, ranges);
		Assert.AreEqual(new ModbusRange(0, 124), ranges[0]);
		Assert.AreEqual(new ModbusRange(65500, 65535), ranges[^1]);
	}

	/// <summary>
	/// Checks that a range contained in another one is not requested twice when the other range
	/// is split.
	/// </summary>
	[TestMethod]
	public void RequestContainedRangeOnlyOnce()
	{
		AssertCombine([new(0, 4), new(6, 20), new(7, 8)], 10, 5, [new(0, 4), new(6, 15), new(16, 20)]);
	}

	/// <summary>
	/// Checks that a gap within the allowed waste is not filled if that saves no request.
	/// </summary>
	[TestMethod]
	public void KeepGapThatSavesNoRequest()
	{
		AssertCombine([new(0, 4), new(6, 6), new(8, 17)], 10, 1, [new(0, 6), new(8, 17)]);
	}

	/// <summary>
	/// Checks that a gap after the last chunk of a split range is filled.
	/// </summary>
	[TestMethod]
	public void FillGapAfterSplitRange()
	{
		AssertCombine([new(0, 149), new(152, 160)], 100, 5, [new(0, 99), new(100, 160)]);
	}

	/// <summary>
	/// Checks that a gap is filled if only a part of the following range fits into the request,
	/// when that saves a request.
	/// </summary>
	[TestMethod]
	public void FillGapIntoPartOfFollowingRange()
	{
		AssertCombine([new(0, 49), new(52, 160)], 100, 5, [new(0, 99), new(100, 160)]);
	}

	/// <summary>
	/// Checks that random ranges are combined into the minimum number of sorted ranges within the
	/// maximum length that cover every requested address once and fill no larger gaps.
	/// </summary>
	/// <remarks>
	/// The minimum number of requests is computed by trying every possible end of each request
	/// over the small address space.
	/// </remarks>
	[TestMethod]
	[DataRow(1)]
	[DataRow(2)]
	[DataRow(3)]
	public void CombineRandomRangesOptimally(int seed)
	{
		var random = new Random(seed);
		for (int run = 0; run < 300; run++)
		{
			int maxLength = random.Next(1, 12);
			int allowedWaste = random.Next(0, 4);
			var ranges = Enumerable.Range(0, random.Next(1, 8))
				.Select(_ => random.Next(0, 60))
				.Select(start => new ModbusRange((ushort)start, (ushort)(start + random.Next(0, 8))))
				.ToArray();

			var combined = ModbusRange.Combine(ranges, maxLength, allowedWaste);

			string input = $"{string.Join(", ", ranges)} (max {maxLength}, waste {allowedWaste})";
			bool[] isRequested = new bool[80];
			foreach (var range in ranges)
			{
				for (int address = range.StartAddress; address <= range.EndAddress; address++)
				{
					isRequested[address] = true;
				}
			}
			AssertValidCombination(combined, isRequested, maxLength, allowedWaste, input);
			Assert.HasCount(
				CountMinimumRequests(isRequested, maxLength, allowedWaste),
				combined,
				input);
		}
	}

	#endregion Combine

	#region Protocol limits

	/// <summary>
	/// Checks the read limits from the Modbus specification.
	/// </summary>
	[TestMethod]
	[DataRow(ModbusObjectType.Coil, 2000)]
	[DataRow(ModbusObjectType.DiscreteInput, 2000)]
	[DataRow(ModbusObjectType.HoldingRegister, 125)]
	[DataRow(ModbusObjectType.InputRegister, 125)]
	public void ProvideMaxReadLengthFromSpecification(ModbusObjectType objectType, int expected)
	{
		Assert.AreEqual(expected, ModbusRange.GetMaxReadLength(objectType));
	}

	/// <summary>
	/// Checks the write limits from the Modbus specification.
	/// </summary>
	[TestMethod]
	[DataRow(ModbusObjectType.Coil, 1968)]
	[DataRow(ModbusObjectType.HoldingRegister, 123)]
	public void ProvideMaxWriteLengthFromSpecification(ModbusObjectType objectType, int expected)
	{
		Assert.AreEqual(expected, ModbusRange.GetMaxWriteLength(objectType));
	}

	#endregion Protocol limits

	#region Helper methods

	/// <summary>
	/// Combines the <paramref name="ranges"/> and compares the result with the
	/// <paramref name="expected"/> ranges.
	/// </summary>
	private static void AssertCombine(
		ModbusRange[] ranges,
		int maxLength,
		int allowedWaste,
		ModbusRange[] expected)
	{
		var actual = ModbusRange.Combine(ranges, maxLength, allowedWaste);
		CollectionAssert.AreEqual(expected, actual.ToArray());
	}

	/// <summary>
	/// Checks that the combined ranges are sorted, within the maximum length, start and end at
	/// requested addresses, cover each requested address exactly once and include no gap larger
	/// than the allowed waste.
	/// </summary>
	private static void AssertValidCombination(
		IList<ModbusRange> combined,
		bool[] isRequested,
		int maxLength,
		int allowedWaste,
		string input)
	{
		int[] coverCounts = new int[isRequested.Length];
		int previousEndAddress = -1;
		foreach (var range in combined)
		{
			Assert.IsGreaterThan(previousEndAddress, (int)range.StartAddress, input);
			Assert.IsLessThanOrEqualTo(maxLength, range.Length, input);
			Assert.IsTrue(isRequested[range.StartAddress], input);
			Assert.IsTrue(isRequested[range.EndAddress], input);
			int gapLength = 0;
			for (int address = range.StartAddress; address <= range.EndAddress; address++)
			{
				coverCounts[address]++;
				gapLength = isRequested[address] ? 0 : gapLength + 1;
				Assert.IsLessThanOrEqualTo(allowedWaste, gapLength, input);
			}
			previousEndAddress = range.EndAddress;
		}
		for (int address = 0; address < isRequested.Length; address++)
		{
			if (isRequested[address])
				Assert.AreEqual(1, coverCounts[address], input);
		}
	}

	/// <summary>
	/// Returns the minimum number of requests that cover the requested addresses, by trying every
	/// end address for each request.
	/// </summary>
	private static int CountMinimumRequests(bool[] isRequested, int maxLength, int allowedWaste)
	{
		// minCounts[a]: the minimum number of requests for the requested addresses from a onwards
		int[] minCounts = new int[isRequested.Length + 1];
		for (int start = isRequested.Length - 1; start >= 0; start--)
		{
			if (!isRequested[start])
			{
				minCounts[start] = minCounts[start + 1];
				continue;
			}
			int best = int.MaxValue;
			int gapLength = 0;
			for (int end = start; end < isRequested.Length && end - start < maxLength; end++)
			{
				gapLength = isRequested[end] ? 0 : gapLength + 1;
				if (gapLength > allowedWaste)
					break;
				if (isRequested[end])
					best = Math.Min(best, 1 + minCounts[end + 1]);
			}
			minCounts[start] = best;
		}
		return minCounts[0];
	}

	#endregion Helper methods
}
