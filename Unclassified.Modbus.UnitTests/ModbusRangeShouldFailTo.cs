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
}
