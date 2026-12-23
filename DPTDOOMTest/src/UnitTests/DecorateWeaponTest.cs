using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using DPTDOOM;
using DPTDOOM.Scripting;
using DPTDOOMTest.CompatibilityTests;

namespace DPTDOOMTest.UnitTests
{
    /// <summary>
    /// DECORATE weapon and ammo actors: converted to SharpScript, applied through the real
    /// library, and checked in WeaponTable/AmmoTable.
    ///
    /// The static tables are shared by the whole process, so every test resets both to the
    /// stock entries and restores the actor table afterwards.
    /// </summary>
    [TestClass]
    public class DecorateWeaponTest
    {
        private ActorTableSnapshot snapshot;

        [TestInitialize]
        public void Before()
        {
            snapshot = ActorTableSnapshot.Take();
            WeaponTable.ResetToStock();
            AmmoTable.ResetToStock();
        }

        [TestCleanup]
        public void After()
        {
            snapshot.Restore();
            WeaponTable.ResetToStock();
            AmmoTable.ResetToStock();
        }

        private static void Apply(string script)
        {
            var library = new ScriptLibrary();
            library.Add(script, "test", DoomInfo.MobjInfos);
            library.ApplyTo(DoomInfo.MobjInfos);

            Assert.AreEqual(0, library.Problems.Count,
                string.Join("; ", new List<string>(library.Problems).ToArray()));
        }

        [TestMethod]
        public void WeaponActionArgumentsAreBakedIntoTheState()
        {
            // A_Lower(20), A_ReFire("Fire"), A_SelectWeapon("kgPistol"): a state stores an
            // action, not its arguments, so the converter bakes them into a player-sprite
            // delegate. The frame must not fall through to "takes no arguments ... ignored".
            var problems = new List<string>();

            var script = DecorateConverter.Convert(
                "ACTOR kgPistol : DoomWeapon 5010\n" +
                "{\n" +
                "  States\n" +
                "  {\n" +
                "  Ready:\n" +
                "    PISG A 1 A_Lower(20)\n" +
                "    Loop\n" +
                "  Fire:\n" +
                "    PISG A 4 A_ReFire(\"Fire\")\n" +
                "    PISG A 4 A_GunFlash\n" +
                "    PISG A 4 A_SelectWeapon(\"kgPistol\")\n" +
                "    Goto Ready\n" +
                "  }\n" +
                "}", DoomInfo.MobjInfos, problems);

            var joined = string.Join("; ", problems.ToArray());

            Assert.IsFalse(joined.Contains("takes no arguments"), joined);
            Assert.IsFalse(joined.Contains("no such action"), joined);
            StringAssert.Contains(script, "WeaponAction(");

            Apply(script);

            int index;
            Assert.IsTrue(WeaponTable.TryGetIndex("kgPistol", out index));

            var weapon = WeaponTable.Get(index);

            Assert.AreNotEqual(MobjState.Null, weapon.ReadyState);

            var ready = DoomInfo.States[(int)weapon.ReadyState];

            Assert.IsNotNull(ready.PlayerAction,
                "A_Lower(20) baked a player action into the ready state");
        }

        [TestMethod]
        public void AWeaponActorIsRegisteredWithItsStatesAndAmmo()
        {
            var problems = new List<string>();

            var script = DecorateConverter.Convert(
                "ACTOR kgPistol : DoomWeapon 5010\n" +
                "{\n" +
                "  Weapon.AmmoType \"kgClip\"\n" +
                "  Weapon.AmmoUse 1\n" +
                "  Weapon.AmmoGive 10\n" +
                "  Weapon.SlotNumber 2\n" +
                "  Weapon.SelectionOrder 100\n" +
                "  States\n" +
                "  {\n" +
                "  Ready:\n" +
                "    PISG A 1 A_WeaponReady\n" +
                "    Loop\n" +
                "  Fire:\n" +
                "    PISG A 4 A_FireBullets(5, 4, 1, 5, \"BulletPuff\", 0, 0)\n" +
                "    Goto Ready\n" +
                "  }\n" +
                "}", DoomInfo.MobjInfos, problems);

            var joined = string.Join("; ", problems.ToArray());

            Assert.IsFalse(joined.Contains("parent"),
                "DoomWeapon is a class name, not an unknown parent: " + joined);
            StringAssert.Contains(script, "Weapon(\"kgPistol\"");

            Apply(script);

            int index;
            Assert.IsTrue(WeaponTable.TryGetIndex("kgPistol", out index),
                "the converted weapon is in WeaponTable");

            var weapon = WeaponTable.Get(index);
            Assert.IsNotNull(weapon);
            Assert.AreNotEqual(MobjState.Null, weapon.ReadyState);
            Assert.AreNotEqual(MobjState.Null, weapon.AttackState);
            Assert.AreEqual(1, weapon.AmmoUse);
            Assert.AreEqual(10, weapon.AmmoGive);
            Assert.AreEqual(2, weapon.Slot);
            Assert.AreEqual(100, weapon.SelectionOrder);
            Assert.IsTrue(weapon.ActorType >= DoomInfo.CustomActorFirst);
            Assert.IsTrue(weapon.AmmoType >= 0, "the weapon points at an ammo type");
            Assert.AreEqual("kgClip", AmmoTable.NameOf(weapon.AmmoType));
        }

        [TestMethod]
        public void AnAmmoActorIsRegisteredWithItsMaximumAndActorType()
        {
            var problems = new List<string>();

            var script = DecorateConverter.Convert(
                "ACTOR kgClip : Ammo\n" +
                "{\n" +
                "  Inventory.MaxAmount 200\n" +
                "  Inventory.Amount 20\n" +
                "}", DoomInfo.MobjInfos, problems);

            Assert.AreEqual(0, problems.Count, string.Join("; ", problems.ToArray()));
            StringAssert.Contains(script, "Ammo(\"kgClip\", 200, 20);");

            Apply(script);

            int index;
            Assert.IsTrue(AmmoTable.TryGetIndex("kgClip", out index),
                "the converted ammo is in AmmoTable");

            var ammo = AmmoTable.Get(index);
            Assert.IsNotNull(ammo);
            Assert.AreEqual(200, ammo.MaxAmount);
            Assert.AreEqual(20, ammo.InitialAmount);
            Assert.IsTrue(ammo.ActorType >= DoomInfo.CustomActorFirst);
            Assert.AreEqual(ActorNames.TypeOf("kgClip"), ammo.ActorType);
        }

        [TestMethod]
        public void AnUnknownWeaponPropertyIsReported()
        {
            var problems = new List<string>();

            DecorateConverter.Convert(
                "ACTOR kgBad : DoomWeapon 5011\n" +
                "{\n" +
                "  Weapon.AmmoType \"Clip\"\n" +
                "  Weapon.NotAThing 7\n" +
                "}", DoomInfo.MobjInfos, problems);

            var joined = string.Join("; ", problems.ToArray());
            StringAssert.Contains(joined, "Weapon.NotAThing");
        }

        [TestMethod]
        public void StockWeaponAndAmmoNamesReuseTheirStockSlots()
        {
            var problems = new List<string>();

            var script = DecorateConverter.Convert(
                "ACTOR Pistol : DoomWeapon 5012\n" +
                "{\n" +
                "  Weapon.AmmoType \"Clip\"\n" +
                "  States\n" +
                "  {\n" +
                "  Ready:\n" +
                "    PISG A 1\n" +
                "    Loop\n" +
                "  }\n" +
                "}\n" +
                "ACTOR Clip : Ammo\n" +
                "{\n" +
                "  Inventory.MaxAmount 100\n" +
                "  Inventory.Amount 20\n" +
                "}", DoomInfo.MobjInfos, problems);

            Assert.AreEqual(0, problems.Count, string.Join("; ", problems.ToArray()));

            Apply(script);

            int weaponIndex;
            Assert.IsTrue(WeaponTable.TryGetIndex("Pistol", out weaponIndex));
            Assert.AreEqual((int)WeaponType.Pistol, weaponIndex,
                "a stock weapon name replaces the stock slot in place");

            int ammoIndex;
            Assert.IsTrue(AmmoTable.TryGetIndex("Clip", out ammoIndex));
            Assert.AreEqual((int)AmmoType.Clip, ammoIndex,
                "a stock ammo name replaces the stock slot in place");

            var ammo = AmmoTable.Get(ammoIndex);
            Assert.AreEqual(100, ammo.MaxAmount);
            Assert.AreEqual(20, ammo.InitialAmount);
        }
    }
}
