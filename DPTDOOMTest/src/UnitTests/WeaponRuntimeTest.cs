//
// Copyright (C) 2026 DartPower Team
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//

using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using DPTDOOM;
using DPTDOOMTest.CompatibilityTests;

namespace DPTDOOMTest.UnitTests
{
    /// <summary>
    /// A mod's own weapon, driven by the WeaponTable, through the real player sprite machine.
    ///
    /// The stock game hard-codes its nine weapons into WeaponBehavior; a DECORATE weapon has a
    /// row in <see cref="WeaponTable"/> instead. These tests feed such a row (states pointing at
    /// the stock pistol frames, ammo from the stock clip) into a real MAP01 world and watch the
    /// psprite follow up / ready / attack and spend the weapon's own ammo type - which is the
    /// whole point: number and behavior must not care that the weapon number is past the enum.
    /// </summary>
    [TestClass]
    public class WeaponRuntimeTest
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
            WeaponTable.ResetToStock();
            AmmoTable.ResetToStock();
            snapshot.Restore();
        }

        /// <summary>
        /// The custom weapon is selected, brought up, reaches ready, fires, and spends its own
        /// ammo type.
        /// </summary>
        [TestMethod]
        public void ACustomWeaponBringsUpReachesReadyFiresAndSpendsItsOwnAmmo()
        {
            using (var content = GameContent.CreateDummy(WadPath.Doom2))
            {
                // The weapon row goes in after CreateDummy reset the tables and before the
                // players are built, because a Player sizes its arrays from the tables.
                var customIndex = RegisterTestGun();

                Assert.AreEqual((int)WeaponType.Count, customIndex,
                    "a named weapon is appended after the stock nine");

                var game = BuildGame(content);
                var world = game.World;
                var player = world.ConsolePlayer;

                Assert.IsFalse(player.WeaponOwned[customIndex], "not owned at level start");

                // Give ownership and ammo, then bring the weapon up by hand.
                player.WeaponOwned[customIndex] = true;
                player.Ammo[(int)AmmoType.Clip] = 50;
                player.ReadyWeapon = (WeaponType)customIndex;
                player.PendingWeapon = (WeaponType)customIndex;

                var cmds = NewCommands();

                world.PlayerBehavior.SetupPlayerSprites(player);

                var psp = player.PlayerSprites[(int)PlayerSprite.Weapon];

                Assert.AreEqual(DoomInfo.States[(int)MobjState.Pistolup], psp.State,
                    "bringing up starts in the custom UpState");
                Assert.AreEqual(customIndex, (int)player.ReadyWeapon,
                    "and the ready weapon is the custom one");

                // Holding fire down is what reaches the ready state, not firing.
                for (var i = 0; i < 24; i++)
                {
                    game.Update(cmds);
                }

                Assert.AreEqual(DoomInfo.States[(int)MobjState.Pistol], psp.State,
                    "the raise settled in the custom ReadyState");

                // Press fire: A_WeaponReady moves the psprite into the custom AttackState.
                cmds[0].Buttons |= TicCmdButtons.Attack;
                game.Update(cmds);

                Assert.AreEqual(DoomInfo.States[(int)MobjState.Pistol1], psp.State,
                    "holding fire entered the custom AttackState");

                // The stock fire frame (FirePistol) spends the weapon's own ammo type, which is
                // the stock clip - through the WeaponTable, not through the stock weapon arrays.
                var ammoBefore = player.Ammo[(int)AmmoType.Clip];

                for (var i = 0; i < 60; i++)
                {
                    game.Update(cmds);
                }

                Assert.IsTrue(player.Ammo[(int)AmmoType.Clip] < ammoBefore,
                    "firing the custom weapon spent the ammo of its own type");
            }
        }

        /// <summary>
        /// Pressing a slot digit picks the owned custom weapon in that slot with the highest
        /// SelectionOrder, even though the stock weapon of the slot is owned too.
        /// </summary>
        [TestMethod]
        public void ASlotDigitPicksTheOwnedCustomWeaponWithTheHighestSelectionOrder()
        {
            using (var content = GameContent.CreateDummy(WadPath.Doom2))
            {
                // Two custom weapons, both in slot 2, different SelectionOrder.
                var low = RegisterTestGun("TestGunLow", 2, 1);
                var high = RegisterTestGun("TestGunHigh", 2, 7);

                var game = BuildGame(content);
                var world = game.World;
                var player = world.ConsolePlayer;

                player.WeaponOwned[low] = true;
                player.WeaponOwned[high] = true;

                // Press digit 2 (slot 2): 0-based weapon value 1, i.e. the pistol slot.
                var cmds = NewCommands();
                cmds[0].Buttons |= TicCmdButtons.Change;
                cmds[0].Buttons |= (byte)(1 << TicCmdButtons.WeaponShift);

                game.Update(cmds);

                Assert.AreEqual(high, (int)player.PendingWeapon,
                    "the slot digit selected the custom weapon with the higher SelectionOrder");
            }
        }

        /// <summary>
        /// A_SelectWeapon resolves a DECORATE class name to the pending weapon, and an empty
        /// name is a no-op (which is what the parameterless reflection wrapper hands it).
        /// </summary>
        [TestMethod]
        public void ASelectWeaponByNameQueuesThePendingWeapon()
        {
            using (var content = GameContent.CreateDummy(WadPath.Doom2))
            {
                var customIndex = RegisterTestGun();

                var game = BuildGame(content);
                var world = game.World;
                var player = world.ConsolePlayer;

                var psp = player.PlayerSprites[(int)PlayerSprite.Weapon];

                world.WeaponBehavior.SelectWeapon(player, "TestGun");

                Assert.AreEqual(customIndex, (int)player.PendingWeapon,
                    "the weapon name resolved to its table index");

                player.PendingWeapon = WeaponType.NoChange;

                world.WeaponBehavior.SelectWeapon(player, "NoSuchWeapon");
                world.WeaponBehavior.SelectWeapon(player, "");

                Assert.AreEqual(WeaponType.NoChange, player.PendingWeapon,
                    "a missing or empty name changes nothing");
            }
        }

        /// <summary>
        /// SetPlayerStateAction installs a player action on a custom state, the hook a script
        /// uses when it wants to close over an argument (like A_SelectWeapon("Name")).
        /// </summary>
        [TestMethod]
        public void SetPlayerStateActionAttachesAPlayerActionToAState()
        {
            using (var content = GameContent.CreateDummy(WadPath.Doom2))
            {
                var customIndex = RegisterTestGun();

                var game = BuildGame(content);
                var world = game.World;
                var player = world.ConsolePlayer;

                var number = DoomInfo.AllocateState();

                Assert.IsTrue(number >= 0, "the reserve handed out a slot");

                Assert.IsTrue(DoomInfo.SetPlayerStateAction(number,
                    (w, p, psp) => w.WeaponBehavior.SelectWeapon(p, "TestGun")),
                    "the action was installed");

                var def = DoomInfo.States[number];

                Assert.IsNotNull(def.PlayerAction, "the state now carries a player action");

                def.PlayerAction(world, player, player.PlayerSprites[(int)PlayerSprite.Weapon]);

                Assert.AreEqual(customIndex, (int)player.PendingWeapon,
                    "the closed-over SelectWeapon ran through the player action");
            }
        }

        // ------------------------------------------------------------ setup

        /// <summary>The helper weapon both table tests use: stock pistol frames, stock clip.</summary>
        private static int RegisterTestGun()
        {
            return RegisterTestGun("TestGun", 2, 3);
        }

        private static int RegisterTestGun(string name, int slot, int selectionOrder)
        {
            var def = new WeaponDef
            {
                Name = name,
                ActorType = -1,
                AmmoType = (int)AmmoType.Clip,
                AmmoUse = 1,
                Slot = slot,
                SelectionOrder = selectionOrder,
                UpState = MobjState.Pistolup,
                DownState = MobjState.Pistoldown,
                ReadyState = MobjState.Pistol,
                AttackState = MobjState.Pistol1,
                FlashState = MobjState.Pistolflash
            };

            return WeaponTable.Register(def);
        }

        private static DoomGame BuildGame(GameContent content)
        {
            var options = new GameOptions();
            options.GameVersion = content.Wad.GameVersion;
            options.GameMode = content.Wad.GameMode;
            options.MissionPack = content.Wad.MissionPack;
            options.Skill = GameSkill.Medium;
            options.Episode = 1;
            options.Map = 1;
            options.Players[0].InGame = true;

            var game = new DoomGame(content, options);
            game.DeferedInitNew();

            var cmds = NewCommands();

            // Let the level come up and the players spawn their bodies and weapons.
            for (var i = 0; i < 5; i++)
            {
                game.Update(cmds);
            }

            return game;
        }

        private static TicCmd[] NewCommands()
        {
            var cmds = new TicCmd[Player.MaxPlayerCount];

            for (var i = 0; i < cmds.Length; i++)
            {
                cmds[i] = new TicCmd();
            }

            return cmds;
        }
    }
}
