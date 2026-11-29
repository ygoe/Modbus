namespace Unclassified.Modbus.UnitTests;

/// <summary>
/// Shows how <see cref="ModbusRange"/> describes, combines and limits address ranges.
/// </summary>
[TestClass]
public class ModbusRangeShould
{
	#region Construction and properties

	/// <summary>
	/// Checks that the length includes both the start and the end address.
	/// </summary>
	[TestMethod]
	public void IncludeStartAndEndInLength()
	{
		Assert.AreEqual(1, new ModbusRange(7).Length);
		Assert.AreEqual(3, new ModbusRange(10, 12).Length);
	}

	/// <summary>
	/// Checks the length of a range that covers the whole address space.
	/// </summary>
	[TestMethod]
	public void CoverWholeAddressSpaceInLength()
	{
		Assert.AreEqual(0x10000, new ModbusRange(0, 65535).Length);
	}

	/// <summary>
	/// Checks that a subrange starts at the offset and keeps the end address.
	/// </summary>
	[TestMethod]
	public void KeepEndAddressInSubrange()
	{
		Assert.AreEqual(new ModbusRange(13, 20), new ModbusRange(10, 20).Subrange(3));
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

	#endregion Helper methods
}
