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
using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using DPTDOOM;
using DPTDOOM.Scripting;
using DPTDOOMTest.CompatibilityTests;

namespace DPTDOOMTest.UnitTests
{
    /// <summary>
    /// The sprite name table, and the reason it exists: a mod's own sprite names.
    ///
    /// Doom's sprite list was an enum, so a PWAD's new monster was rejected frame by frame with
    /// "no such sprite" while its pictures sat in the WAD unread - 683 frames of ademo1.wad. The
    /// table is the fix, and these tests check the two halves that can silently disagree: that a
    /// name joins the table, and that the table's answer maps to the pictures that were loaded.
    /// </summary>
    [TestClass]
    public class SpriteTableTest
    {
        private ActorTableSnapshot snapshot;

        [TestInitialize]
        public void Before()
        {
            snapshot = ActorTableSnapshot.Take();
            SpriteTable.ResetToStock();
        }

        [TestCleanup]
        public void After()
        {
            SpriteTable.ResetToStock();
            snapshot.Restore();
        }

        [TestMethod]
        public void TheStockTableAgreesWithTheEnum()
        {
            // Indices are stored in states and in saves, so the table's order has to be the enum's
            // order, entry for entry. One extra or missing name at the front would shift every
            // sprite in the game.
            Assert.AreEqual((int)Sprite.Count, SpriteTable.Count, "one name per enum value");
            Assert.AreEqual("TROO", SpriteTable.NameOf((int)Sprite.TROO));
            Assert.AreEqual("TNT1", SpriteTable.NameOf((int)Sprite.TNT1));
        }

        [TestMethod]
        public void ANewNameIsAppendedAndFoundRegardlessOfCase()
        {
            var stock = SpriteTable.Count;

            var index = SpriteTable.Register("FDTH");

            Assert.AreEqual(stock, index, "a new name goes after the stock ones");
            Assert.AreEqual(stock + 1, SpriteTable.Count);

            int found;
            Assert.IsTrue(SpriteTable.TryGetIndex("fdth", out found), "a mod writes either case");
            Assert.AreEqual(index, found);
            Assert.AreEqual(index, SpriteTable.Register("FDTH"), "registering twice is harmless");
        }

        [TestMethod]
        public void ResetDropsTheNamesAPreviousLoadAdded()
        {
            // A process that loads two WADs - the test suite does this constantly - must not carry
            // the first one's names into the second, or a test passes because of what ran before it.
            SpriteTable.Register("FDTH");
            Assert.IsTrue(SpriteTable.Count > (int)Sprite.Count);

            SpriteTable.ResetToStock();

            Assert.AreEqual((int)Sprite.Count, SpriteTable.Count);

            int ignored;
            Assert.IsFalse(SpriteTable.TryGetIndex("FDTH", out ignored));
        }

        [TestMethod]
        public void AWadsOwnSpriteIsKnownByNameAndHasAPicture()
        {
            var path = BuildSpriteWad(false);

            try
            {
                LoadReport.Clear();

                var stock = SpriteTable.Count;

                using (var wad = new Wad(new[] { path }))
                {
                    var lookup = new SpriteLookup(wad);

                    Assert.IsTrue(SpriteTable.Count > stock,
                        "the WAD's own sprite name joined the table");

                    int index;
                    Assert.IsTrue(SpriteTable.TryGetIndex("FDTH", out index), "FDTH is known");
                    Assert.IsTrue(index >= stock, "and it sits after the stock names");

                    Sprite sprite;
                    Assert.IsTrue(ScriptActorApi.TryParseSprite("FDTH", out sprite),
                        "and the DECORATE converter can name it");
                    Assert.AreEqual(index, (int)sprite);

                    var def = lookup[sprite];

                    Assert.IsTrue(def.Frames.Length > 0, "the frame exists");
                    Assert.AreEqual(2, def.Frames[0].Patches[0].Width,
                        "and it holds the two-pixel picture from the WAD");
                }
            }
            finally
            {
                TryDelete(path);
            }
        }

        [TestMethod]
        public void AFrameNamingTheWadsOwnSpriteConverts()
        {
            // The half that was broken: the name was in the table's reach only after the script
            // phase, so the converter dropped the frame before the pictures were even read.
            SpriteTable.Register("FDTH");

            var problems = new List<string>();

            var actors = DecorateConverter.Parse(
                "ACTOR Keeper 3001\n{\n  States\n  {\n  See:\n    FDTH A 4\n  }\n}",
                problems);

            Assert.AreEqual(1, actors.Count);
            CollectionAssert.AreEqual(new string[0], problems.ToArray(),
                string.Join("; ", problems.ToArray()));
        }

        [TestMethod]
        public void ABrokenSpriteLumpIsReportedAndTheRestStillLoads()
        {
            // A lump inside the sprite section that is not a picture. DOOM ACE's WAD is full of
            // lumps like this on purpose; before the table grew, these names were skipped by
            // accident, and reading them turned a warning into an exception inside the loader.
            var path = BuildSpriteWad(true);

            try
            {
                LoadReport.Clear();

                using (var wad = new Wad(new[] { path }))
                {
                    var lookup = new SpriteLookup(wad);

                    int broken;
                    Assert.IsTrue(SpriteTable.TryGetIndex("BRK2", out broken),
                        "the broken name is still a name");

                    var def = lookup[(Sprite)broken];

                    Assert.IsTrue(def.Frames.Length > 0, "the frame is kept");
                    Assert.AreEqual(0, def.Frames[0].Patches[0].Width,
                        "and draws nothing, rather than taking the load down");

                    var text = LoadReport.Describe();

                    StringAssert.Contains(text, "bad patch", text);
                    StringAssert.Contains(text, "BRK2", text);
                }
            }
            finally
            {
                TryDelete(path);
            }
        }

        // ------------------------------------------------------------ a mod item

        /// <summary>
        /// An item whose sprite this engine has no pickup rule for is left in the world, and
        /// touching it is not an exception.
        ///
        /// The engine identifies an item by the sprite it draws, and its switch over those sprites
        /// ended in <c>throw new Exception("Unknown gettable thing!")</c> - unreachable while only
        /// stock sprites existed, and reachable now that a mod brings its own. A thrown exception
        /// here is thrown from the movement code, once per touching player, which is the worst
        /// place in the engine for one.
        /// </summary>
        [TestMethod]
        public void AnItemWithAModsOwnSpriteIsLeftWhereItIsInsteadOfThrowing()
        {
            using (var content = GameContent.CreateDummy(WadPath.Doom2))
            {
                var world = BuildMap01(content);

                // A sprite number no stock item has: exactly what a mod's own artifact looks like.
                var modSprite = (Sprite)SpriteTable.Register("STUF");

                var player = world.ConsolePlayer;

                var item = world.ThingAllocation.SpawnMobj(
                    player.Mobj.X, player.Mobj.Y, player.Mobj.Z, MobjType.Barrel);

                Assert.IsNotNull(item, "the item was placed");

                item.Sprite = modSprite;
                item.Flags |= MobjFlags.Special | MobjFlags.CountItem;

                var pickup = new ItemPickup(world);

                // The point: no exception. Before the guard this threw, and the game was over.
                pickup.TouchSpecialThing(item, player.Mobj);

                Assert.AreEqual(0, player.ItemCount,
                    "the count was not incremented, so the item was left rather than eaten");

                // And it is still in the world, still drawable - the player can see what happened.
                Assert.AreNotSame(null, item.State, "the item still has its state");
            }
        }

        private static World BuildMap01(GameContent content)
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

            // TicCmd is a class, so an array of them starts full of nulls.
            var cmds = new TicCmd[Player.MaxPlayerCount];

            for (var i = 0; i < cmds.Length; i++)
            {
                cmds[i] = new TicCmd();
            }

            game.Update(cmds);

            return game.World;
        }

        // ------------------------------------------------------------ a two-lump WAD

        /// <summary>
        /// A WAD with one sprite section holding a picture called FDTH, and optionally a lump
        /// called BRK2 that claims to be a picture and is not.
        /// </summary>
        private static string BuildSpriteWad(bool withBrokenLump)
        {
            var lumps = new List<KeyValuePair<string, byte[]>>
            {
                Lump("S_START", new byte[0]),
                Lump("FDTHA0", MakeTwoByTwoPatch())
            };

            if (withBrokenLump)
            {
                // Two columns declared, and the lump is eight bytes long: the column table alone
                // would need sixteen.
                var broken = new byte[8];
                WriteInt16(broken, 0, 2);
                WriteInt16(broken, 2, 2);

                lumps.Add(Lump("BRK2A0", broken));
            }

            lumps.Add(Lump("S_END", new byte[0]));

            // The WAD reader refuses a file it cannot identify as a game, and a map marker is how
            // it tells: the content of the marker is never read.
            lumps.Add(Lump("MAP01", new byte[0]));

            var path = Path.Combine(
                Path.GetTempPath(), "dptdoom-sprites-" + Guid.NewGuid().ToString("N") + ".wad");

            WriteWad(path, lumps);
            return path;
        }

        /// <summary>A valid 2x2 patch with one post per column.</summary>
        private static byte[] MakeTwoByTwoPatch()
        {
            var data = new byte[30];

            WriteInt16(data, 0, 2);
            WriteInt16(data, 2, 2);
            WriteInt32(data, 8, 16);
            WriteInt32(data, 12, 23);

            WritePost(data, 16);
            WritePost(data, 23);

            return data;
        }

        private static void WritePost(byte[] data, int offset)
        {
            data[offset] = 0;
            data[offset + 1] = 2;
            data[offset + 2] = 0;
            data[offset + 3] = 1;
            data[offset + 4] = 2;
            data[offset + 5] = 0;
            data[offset + 6] = 0xFF;
        }

        private static void WriteInt16(byte[] data, int offset, int value)
        {
            data[offset] = (byte)(value & 0xFF);
            data[offset + 1] = (byte)((value >> 8) & 0xFF);
        }

        private static void WriteInt32(byte[] data, int offset, int value)
        {
            data[offset] = (byte)(value & 0xFF);
            data[offset + 1] = (byte)((value >> 8) & 0xFF);
            data[offset + 2] = (byte)((value >> 16) & 0xFF);
            data[offset + 3] = (byte)((value >> 24) & 0xFF);
        }

        private static KeyValuePair<string, byte[]> Lump(string name, byte[] data)
        {
            return new KeyValuePair<string, byte[]>(name, data);
        }

        private static void WriteWad(string path, List<KeyValuePair<string, byte[]>> lumps)
        {
            using (var output = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (var writer = new BinaryWriter(output))
            {
                writer.Write(Encoding.ASCII.GetBytes("PWAD"));
                writer.Write(lumps.Count);

                var tableOffset = 12;
                var dataOffset = tableOffset + 16 * lumps.Count;
                writer.Write(tableOffset);

                var data = new MemoryStream();
                var offsets = new List<int>();
                var sizes = new List<int>();

                foreach (var lump in lumps)
                {
                    offsets.Add(dataOffset + (int)data.Length);
                    sizes.Add(lump.Value.Length);
                    data.Write(lump.Value, 0, lump.Value.Length);
                }

                for (var i = 0; i < lumps.Count; i++)
                {
                    var name = new byte[8];
                    var ascii = Encoding.ASCII.GetBytes(lumps[i].Key);
                    Array.Copy(ascii, name, Math.Min(8, ascii.Length));

                    writer.Write(offsets[i]);
                    writer.Write(sizes[i]);
                    writer.Write(name);
                }

                writer.Write(data.ToArray());
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (IOException)
            {
            }
        }
    }
}