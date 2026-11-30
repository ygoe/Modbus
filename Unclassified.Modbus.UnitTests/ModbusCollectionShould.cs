using System.Text;

namespace Unclassified.Modbus.UnitTests;

/// <summary>
/// Shows how <see cref="ModbusCollection"/> manages its objects and stores typed values.
/// </summary>
[TestClass]
public class ModbusCollectionShould
{
	#region Construction and object management

	/// <summary>
	/// Checks that the constructor takes the object type from the specified objects.
	/// </summary>
	[TestMethod]
	public void TakeObjectTypeFromObjects()
	{
		var collection = new ModbusCollection([new ModbusCoil { Address = 3, State = true }]);

		Assert.AreEqual(ModbusObjectType.Coil, collection.ObjectType);
		Assert.IsTrue(collection.GetState(3));
	}

	/// <summary>
	/// Checks that of several objects at the same address the constructor keeps the last one.
	/// </summary>
	[TestMethod]
	public void KeepLastObjectOfSameAddressInConstructor()
	{
		var collection = new ModbusCollection(
			[
				new ModbusHoldingRegister { Address = 5, Value = 1 },
				new ModbusHoldingRegister { Address = 5, Value = 2 }
			]);

		Assert.AreEqual(1, collection.Count);
		Assert.AreEqual((ushort)2, collection.GetUInt16(5));
	}

	/// <summary>
	/// Checks that clearing removes all objects and keeps the object type.
	/// </summary>
	[TestMethod]
	public void RemoveAllObjectsOnClear()
	{
		var collection = new ModbusCollection(ModbusObjectType.Coil);
		collection.SetState(1, true);
		collection.SetState(2, false);

		collection.Clear();

		Assert.AreEqual(0, collection.Count);
		Assert.AreEqual(ModbusObjectType.Coil, collection.ObjectType);
	}

	/// <summary>
	/// Checks that adding an object replaces an existing object at the same address.
	/// </summary>
	[TestMethod]
	public void ReplaceObjectAtSameAddress()
	{
		var collection = new ModbusCollection(ModbusObjectType.HoldingRegister);
		collection.Add(new ModbusHoldingRegister { Address = 5, Value = 1 });
		collection.Add(new ModbusHoldingRegister { Address = 5, Value = 2 });

		Assert.AreEqual(1, collection.Count);
		Assert.AreEqual((ushort)2, collection.GetUInt16(5));
	}

	/// <summary>
	/// Checks that the ranges of the contained objects are combined.
	/// </summary>
	[TestMethod]
	public void CombineAddressesToRanges()
	{
		var collection = new ModbusCollection(ModbusObjectType.Coil);
		foreach (int address in new[] { 5, 0, 1, 2 })
		{
			collection.SetState(address, true);
		}

		var ranges = collection.GetRanges(10, 0);

		ModbusRange[] expected = [new(0, 2), new(5)];
		CollectionAssert.AreEqual(expected, ranges.ToArray());
	}

	/// <summary>
	/// Checks that an object is only contained if both its address and its value match.
	/// </summary>
	[TestMethod]
	public void ContainObjectWithSameAddressAndValue()
	{
		var collection = new ModbusCollection(ModbusObjectType.HoldingRegister);
		collection.SetUInt16(5, 1);

		Assert.IsTrue(collection.Contains(new ModbusHoldingRegister { Address = 5, Value = 1 }));
		Assert.IsFalse(collection.Contains(new ModbusHoldingRegister { Address = 5, Value = 2 }));
		Assert.IsFalse(collection.Contains(new ModbusHoldingRegister { Address = 6, Value = 1 }));
	}

	/// <summary>
	/// Checks that an object is only removed if both its address and its value match.
	/// </summary>
	[TestMethod]
	public void RemoveObjectWithSameAddressAndValue()
	{
		var collection = new ModbusCollection(ModbusObjectType.HoldingRegister);
		collection.SetUInt16(5, 1);

		Assert.IsFalse(collection.Remove(new ModbusHoldingRegister { Address = 5, Value = 2 }));
		Assert.IsTrue(collection.Remove(new ModbusHoldingRegister { Address = 5, Value = 1 }));
		Assert.AreEqual(0, collection.Count);
	}

	/// <summary>
	/// Checks that the objects are copied to an array, which LINQ also uses for collections.
	/// </summary>
	[TestMethod]
	public void CopyAllObjects()
	{
		var collection = new ModbusCollection(ModbusObjectType.Coil);
		collection.SetState(1, true);
		collection.SetState(2, false);
		var array = new IModbusObject[3];

		collection.CopyTo(array, 1);
		var list = collection.ToList();

		IModbusObject[] expected =
		[
			new ModbusCoil { Address = 1, State = true },
			new ModbusCoil { Address = 2, State = false }
		];
		Assert.IsNull(array[0]);
		CollectionAssert.AreEquivalent(expected, array[1..]);
		CollectionAssert.AreEquivalent(expected, list);
	}

	/// <summary>
	/// Checks that objects can be set and read at the first and the last address.
	/// </summary>
	[TestMethod]
	[DataRow(0)]
	[DataRow(0xffff)]
	public void RoundTripAddressSpaceBoundary(int address)
	{
		var collection = new ModbusCollection(ModbusObjectType.HoldingRegister);

		collection.SetUInt16(address, 0xbeef);

		Assert.AreEqual(1, collection.Count);
		Assert.AreEqual((ushort)0xbeef, collection.GetUInt16(address));
	}

	#endregion Construction and object management

	#region Typed values

	/// <summary>
	/// Checks that a bit value can be read back.
	/// </summary>
	[TestMethod]
	public void RoundTripState()
	{
		var collection = new ModbusCollection(ModbusObjectType.DiscreteInput);
		collection.SetState(10, true);
		collection.SetState(11, false);

		Assert.IsTrue(collection.GetState(10));
		Assert.IsFalse(collection.GetState(11));
	}

	/// <summary>
	/// Checks that 16-bit values can be read back, also as the other signedness.
	/// </summary>
	[TestMethod]
	public void RoundTripInt16()
	{
		var collection = new ModbusCollection(ModbusObjectType.InputRegister);
		collection.SetInt16(0, -2);

		Assert.AreEqual((short)-2, collection.GetInt16(0));
		Assert.AreEqual((ushort)0xfffe, collection.GetUInt16(0));
	}

	/// <summary>
	/// Checks that 32-bit values are stored with the high word first.
	/// </summary>
	[TestMethod]
	public void StoreUInt32HighWordFirst()
	{
		var collection = new ModbusCollection(ModbusObjectType.HoldingRegister);
		collection.SetUInt32(100, 0x12345678);

		Assert.AreEqual((ushort)0x1234, collection.GetUInt16(100));
		Assert.AreEqual((ushort)0x5678, collection.GetUInt16(101));
		Assert.AreEqual(0x12345678u, collection.GetUInt32(100));
	}

	/// <summary>
	/// Checks that signed 32-bit values can be read back.
	/// </summary>
	[TestMethod]
	public void RoundTripInt32()
	{
		var collection = new ModbusCollection(ModbusObjectType.HoldingRegister);
		collection.SetInt32(0, -123456789);

		Assert.AreEqual(-123456789, collection.GetInt32(0));
	}

	/// <summary>
	/// Checks that 64-bit values are stored with the high word first.
	/// </summary>
	[TestMethod]
	public void StoreUInt64HighWordFirst()
	{
		var collection = new ModbusCollection(ModbusObjectType.HoldingRegister);
		collection.SetUInt64(0, 0x0123456789abcdef);

		Assert.AreEqual((ushort)0x0123, collection.GetUInt16(0));
		Assert.AreEqual((ushort)0x4567, collection.GetUInt16(1));
		Assert.AreEqual((ushort)0x89ab, collection.GetUInt16(2));
		Assert.AreEqual((ushort)0xcdef, collection.GetUInt16(3));
		Assert.AreEqual(0x0123456789abcdefUL, collection.GetUInt64(0));
	}

	/// <summary>
	/// Checks that signed 64-bit values can be read back.
	/// </summary>
	[TestMethod]
	public void RoundTripInt64()
	{
		var collection = new ModbusCollection(ModbusObjectType.HoldingRegister);
		collection.SetInt64(0, -1234567890123456789);

		Assert.AreEqual(-1234567890123456789, collection.GetInt64(0));
	}

	/// <summary>
	/// Checks that single precision values are stored as IEEE 754 bits with the high word first.
	/// </summary>
	[TestMethod]
	public void StoreSingleHighWordFirst()
	{
		var collection = new ModbusCollection(ModbusObjectType.HoldingRegister);
		collection.SetSingle(0, 1.5f);

		Assert.AreEqual((ushort)0x3fc0, collection.GetUInt16(0));
		Assert.AreEqual((ushort)0x0000, collection.GetUInt16(1));
		Assert.AreEqual(1.5f, collection.GetSingle(0));
	}

	/// <summary>
	/// Checks that double precision values can be read back.
	/// </summary>
	[TestMethod]
	public void RoundTripDouble()
	{
		var collection = new ModbusCollection(ModbusObjectType.HoldingRegister);
		collection.SetDouble(0, -1234.5678);

		Assert.AreEqual(-1234.5678, collection.GetDouble(0));
	}

	/// <summary>
	/// Checks that 8-bit strings store 2 characters per register, the first in the high byte.
	/// </summary>
	[TestMethod]
	public void StoreString8WithTwoCharactersPerRegister()
	{
		var collection = new ModbusCollection(ModbusObjectType.HoldingRegister);
		collection.SetString8(0, "ABCD");

		Assert.AreEqual((ushort)0x4142, collection.GetUInt16(0));
		Assert.AreEqual((ushort)0x4344, collection.GetUInt16(1));
		Assert.AreEqual("ABCD", collection.GetString8(0, 4));
	}

	/// <summary>
	/// Checks that an 8-bit string of odd length leaves the last low byte zero.
	/// </summary>
	[TestMethod]
	public void PadString8OfOddLength()
	{
		var collection = new ModbusCollection(ModbusObjectType.HoldingRegister);
		collection.SetString8(0, "ABC");

		Assert.AreEqual(2, collection.Count);
		Assert.AreEqual((ushort)0x4300, collection.GetUInt16(1));
		Assert.AreEqual("ABC", collection.GetString8(0, 3));
	}

	/// <summary>
	/// Checks that 8-bit strings store characters above 127 with the specified single-byte
	/// encoding.
	/// </summary>
	[TestMethod]
	public void StoreString8WithLatin1Characters()
	{
		var collection = new ModbusCollection(ModbusObjectType.HoldingRegister);
		string text = new([(char)0x00c4, (char)0x00e9]);

		collection.SetString8(0, text, Encoding.Latin1);

		Assert.AreEqual((ushort)0xc4e9, collection.GetUInt16(0));
		Assert.AreEqual(text, collection.GetString8(0, 2, Encoding.Latin1));
	}

	/// <summary>
	/// Checks that 16-bit strings store 1 character per register.
	/// </summary>
	[TestMethod]
	public void StoreString16WithOneCharacterPerRegister()
	{
		var collection = new ModbusCollection(ModbusObjectType.HoldingRegister);
		string text = new([(char)0x00c4, (char)0x20ac]);
		collection.SetString16(0, text);

		Assert.AreEqual((ushort)0x00c4, collection.GetUInt16(0));
		Assert.AreEqual((ushort)0x20ac, collection.GetUInt16(1));
		Assert.AreEqual(text, collection.GetString16(0, 2));
	}

	/// <summary>
	/// Checks that a value whose last register is at address 0xffff is stored.
	/// </summary>
	[TestMethod]
	public void StoreUInt64EndingAtLastAddress()
	{
		var collection = new ModbusCollection(ModbusObjectType.HoldingRegister);

		collection.SetUInt64(0xfffc, 0x0001_0002_0003_0004);

		Assert.AreEqual(0x0001_0002_0003_0004UL, collection.GetUInt64(0xfffc));
	}

	#endregion Typed values
}
