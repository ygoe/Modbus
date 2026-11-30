namespace Unclassified.Modbus.UnitTests;

/// <summary>
/// Shows how <see cref="ModbusRange"/> rejects invalid ranges and object types.
/// </summary>
[TestClass]
public class ModbusRangeShouldFailTo
{
	/// <summary>
	/// Checks that the constructor rejects an end address before the start address.
	/// </summary>
	[TestMethod]
	public void ConstructWithEndBeforeStart()
	{
		Assert.ThrowsExactly<ArgumentException>(() => new ModbusRange(5, 4));
	}

	/// <summary>
	/// Checks that read-only object types have no write limit.
	/// </summary>
	[TestMethod]
	[DataRow(ModbusObjectType.DiscreteInput)]
	[DataRow(ModbusObjectType.InputRegister)]
	[DataRow(ModbusObjectType.None)]
	public void GetMaxWriteLengthOfReadOnlyType(ModbusObjectType objectType)
	{
		Assert.ThrowsExactly<ArgumentException>(() => ModbusRange.GetMaxWriteLength(objectType));
	}

	/// <summary>
	/// Checks that there is no read limit without an object type.
	/// </summary>
	[TestMethod]
	public void GetMaxReadLengthOfNoType()
	{
		Assert.ThrowsExactly<ArgumentException>(() => ModbusRange.GetMaxReadLength(ModbusObjectType.None));
	}

	/// <summary>
	/// Checks that a subrange that would start after the end address is rejected.
	/// </summary>
	[TestMethod]
	public void CreateSubrangePastEnd()
	{
		var range = new ModbusRange(10, 20);

		Assert.ThrowsExactly<ArgumentException>(() => range.Subrange(11));
	}

	/// <summary>
	/// Checks that the data type factory methods reject an empty range and a range past the end
	/// of the address space.
	/// </summary>
	[TestMethod]
	[DynamicData(nameof(InvalidDataTypeRanges))]
	public void CreateRangeForDataTypeOutsideAddressSpace(Func<ModbusRange> createRange)
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => createRange());
	}

	/// <summary>
	/// Creates ranges with no values or values past the address 0xffff.
	/// </summary>
	public static IEnumerable<object[]> InvalidDataTypeRanges =>
	[
		[(() => ModbusRange.ForInt16(0, 0))],
		[(() => ModbusRange.ForInt16(10, -1))],
		[(() => ModbusRange.ForInt32(0xffff, 1))],
		[(() => ModbusRange.ForInt64(0xfffd, 1))],
		[(() => ModbusRange.ForSingle(0xffff, 1))],
		[(() => ModbusRange.ForDouble(0, int.MaxValue))],
		[(() => ModbusRange.ForString8(0xffff, 3))],
		[(() => ModbusRange.ForString16(0xfffe, 3))]
	];
}
