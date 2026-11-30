using System.Text;

namespace Unclassified.Modbus.UnitTests;

/// <summary>
/// Shows how <see cref="ModbusCollection"/> rejects invalid objects and values.
/// </summary>
[TestClass]
public class ModbusCollectionShouldFailTo
{
	#region Construction and object management

	/// <summary>
	/// Checks that the constructor rejects an empty set of objects.
	/// </summary>
	[TestMethod]
	public void ConstructWithoutObjects()
	{
		IModbusObject[] objects = [];
		Assert.ThrowsExactly<ArgumentException>(() => new ModbusCollection(objects));
	}

	/// <summary>
	/// Checks that the constructor rejects objects of different types.
	/// </summary>
	[TestMethod]
	public void ConstructWithMixedTypes()
	{
		IModbusObject[] objects =
		[
			new ModbusCoil { Address = 0 },
			new ModbusDiscreteInput { Address = 1 }
		];
		Assert.ThrowsExactly<ArgumentException>(() => new ModbusCollection(objects));
	}

	/// <summary>
	/// Checks that adding an object of another type is rejected.
	/// </summary>
	[TestMethod]
	public void AddObjectOfOtherType()
	{
		var collection = new ModbusCollection(ModbusObjectType.Coil);

		var discreteInput = new ModbusDiscreteInput();
		Assert.ThrowsExactly<InvalidOperationException>(() => collection.Add(discreteInput));
	}

	/// <summary>
	/// Checks that bit values cannot be set in a register collection.
	/// </summary>
	[TestMethod]
	public void SetStateInRegisterCollection()
	{
		var collection = new ModbusCollection(ModbusObjectType.HoldingRegister);

		Assert.ThrowsExactly<InvalidOperationException>(() => collection.SetState(0, true));
	}

	/// <summary>
	/// Checks that word values cannot be set in a coil collection.
	/// </summary>
	[TestMethod]
	public void SetUInt16InCoilCollection()
	{
		var collection = new ModbusCollection(ModbusObjectType.Coil);

		Assert.ThrowsExactly<InvalidOperationException>(() => collection.SetUInt16(0, 1));
	}

	/// <summary>
	/// Checks that reading an address without an object is rejected.
	/// </summary>
	[TestMethod]
	public void GetMissingObject()
	{
		var collection = new ModbusCollection(ModbusObjectType.HoldingRegister);
		collection.SetUInt16(5, 1);

		Assert.ThrowsExactly<InvalidOperationException>(() => collection.GetUInt16(6));
	}

	/// <summary>
	/// Checks that reading a bit value from a register is rejected.
	/// </summary>
	[TestMethod]
	public void GetStateFromRegisterCollection()
	{
		var collection = new ModbusCollection(ModbusObjectType.HoldingRegister);
		collection.SetUInt16(5, 1);

		Assert.ThrowsExactly<InvalidOperationException>(() => collection.GetState(5));
	}

	#endregion Construction and object management

	#region Typed values

	/// <summary>
	/// Checks that 8-bit strings are only supported with single-byte encodings.
	/// </summary>
	[TestMethod]
	public void SetString8WithMultiByteEncoding()
	{
		var collection = new ModbusCollection(ModbusObjectType.HoldingRegister);

		Assert.ThrowsExactly<ArgumentException>(
			() => collection.SetString8(0, "AB", Encoding.UTF8));
	}

	/// <summary>
	/// Checks that values that run past the end of the address space are rejected without
	/// changing any object.
	/// </summary>
	[TestMethod]
	[DynamicData(nameof(SettersPastAddressSpace))]
	public void SetValuePastAddressSpace(Action<ModbusCollection> setValue)
	{
		var collection = new ModbusCollection(ModbusObjectType.HoldingRegister);
		collection.SetUInt16(0xfffe, 7);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => setValue(collection));

		Assert.AreEqual(1, collection.Count);
		Assert.AreEqual(7, collection.GetUInt16(0xfffe));
	}

	/// <summary>
	/// Sets values that start at 0xfffe or before and end after 0xffff.
	/// </summary>
	public static IEnumerable<object[]> SettersPastAddressSpace =>
	[
		[(Action<ModbusCollection>)(c => c.SetUInt16(0x10000, 1))],
		[(Action<ModbusCollection>)(c => c.SetUInt32(0xffff, 1))],
		[(Action<ModbusCollection>)(c => c.SetUInt64(0xfffd, 1))],
		[(Action<ModbusCollection>)(c => c.SetString8(0xfffe, "ABCDE"))],
		[(Action<ModbusCollection>)(c => c.SetString16(0xfffe, "ABC"))]
	];

	/// <summary>
	/// Checks that a negative address is rejected.
	/// </summary>
	[TestMethod]
	public void SetStateAtNegativeAddress()
	{
		var collection = new ModbusCollection(ModbusObjectType.Coil);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => collection.SetState(-1, true));
	}

	#endregion Typed values
}
