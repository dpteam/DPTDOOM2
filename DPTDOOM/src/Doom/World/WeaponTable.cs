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

namespace DPTDOOM
{
    /// <summary>
    /// One weapon: the states its player sprite runs and the numbers that connect it to ammo.
    ///
    /// The stock game keeps all of this in <see cref="WeaponInfo"/> and in a switch inside
    /// <see cref="WeaponBehavior"/>. A DECORATE weapon brings its own states and its own numbers,
    /// so the same data has a name here and can be appended to. The stock nine are filled from
    /// <see cref="DoomInfo.WeaponInfos"/> in their enum order, which is what a save stores.
    ///
    /// Every state is a plain state number (<see cref="MobjState"/>), so a weapon's frames are
    /// converted by the same DECORATE state reader as a monster's and drawn by the same sprite
    /// renderer. <see cref="MobjState.Null"/> means "this weapon has no such state": a stock weapon
    /// has no separate select or alt-fire states, and that is not an error.
    /// </summary>
    public sealed class WeaponDef
    {
        public string Name;

        /// <summary>The actor a pickup spawns, or -1 for a weapon that is only given by script.</summary>
        public int ActorType = -1;

        /// <summary>Index into <see cref="AmmoTable"/>, or -1 for a weapon that uses no ammo.</summary>
        public int AmmoType = -1;
        public int AmmoUse = 1;
        public int AmmoGive = 0;

        /// <summary>Alt-fire ammo, when a weapon uses a second type; -1 for the same as the primary.</summary>
        public int AmmoType2 = -1;
        public int AmmoUse2 = 0;
        public int AmmoGive2 = 0;

        /// <summary>Weapon slot (1..9) and the order weapons in a slot are tried in.</summary>
        public int Slot = -1;
        public int SelectionOrder = 0;

        public MobjState ReadyState = MobjState.Null;
        public MobjState SelectState = MobjState.Null;
        public MobjState DeselectState = MobjState.Null;
        public MobjState AttackState = MobjState.Null;
        public MobjState FlashState = MobjState.Null;
        public MobjState AltFireState = MobjState.Null;
        public MobjState AltFlashState = MobjState.Null;
        public MobjState UpState = MobjState.Null;
        public MobjState DownState = MobjState.Null;

        /// <summary>What the pickup says, or null to say nothing new.</summary>
        public string PickupMessage;
    }

    /// <summary>
    /// The weapons this run knows: the stock nine first, a mod's own after them.
    ///
    /// Same scheme as <see cref="SpriteTable"/> and <see cref="AmmoTable"/>: the stock order is
    /// kept so a save written by a stock game still means the same weapons, and a mod's weapons are
    /// appended. The <see cref="WeaponType"/> enum stays the value type - an <c>enum</c> in C# is
    /// an integer and a cast past <see cref="WeaponType.Count"/> is legal - so player state, saves
    /// and network commands keep storing a weapon number.
    ///
    /// The table is reset at the START of every load and filled from the WAD before the scripts
    /// run, exactly like the sprite table: the converter names a weapon and its states while it
    /// reads DECORATE, and a table filled afterwards is a table the converter never sees.
    /// </summary>
    public static class WeaponTable
    {
        private static readonly List<WeaponDef> defs = new List<WeaponDef>();
        private static readonly Dictionary<string, int> indices =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        static WeaponTable()
        {
            ResetToStock();
        }

        public static int Count
        {
            get { return defs.Count; }
        }

        public static void ResetToStock()
        {
            defs.Clear();
            indices.Clear();

            for (var i = 0; i < (int)WeaponType.Count; i++)
            {
                var info = DoomInfo.WeaponInfos[i];
                var def = new WeaponDef();

                def.Name = StockName(i);
                def.ActorType = -1;
                def.AmmoType = (int)info.Ammo < (int)AmmoType.Count ? (int)info.Ammo : -1;
                def.AmmoUse = StockAmmoUse(i, info);
                def.AmmoGive = 0;
                def.Slot = StockSlot(i);
                def.SelectionOrder = 0;
                def.UpState = info.UpState;
                def.DownState = info.DownState;
                def.ReadyState = info.ReadyState;
                def.AttackState = info.AttackState;
                def.FlashState = info.FlashState;

                defs.Add(def);
                indices[def.Name] = i;
            }
        }

        /// <summary>The ZDoom class name of a stock weapon, which is what a mod inherits from.</summary>
        private static string StockName(int weapon)
        {
            switch ((WeaponType)weapon)
            {
                case WeaponType.Fist: return "Fist";
                case WeaponType.Pistol: return "Pistol";
                case WeaponType.Shotgun: return "Shotgun";
                case WeaponType.Chaingun: return "Chaingun";
                case WeaponType.Missile: return "RocketLauncher";
                case WeaponType.Plasma: return "PlasmaRifle";
                case WeaponType.Bfg: return "BFG9000";
                case WeaponType.Chainsaw: return "Chainsaw";
                case WeaponType.SuperShotgun: return "SuperShotgun";
                default: return "";
            }
        }

        private static int StockSlot(int weapon)
        {
            switch ((WeaponType)weapon)
            {
                case WeaponType.Fist: return 1;
                case WeaponType.Chainsaw: return 1;
                case WeaponType.Pistol: return 2;
                case WeaponType.Shotgun: return 3;
                case WeaponType.SuperShotgun: return 3;
                case WeaponType.Chaingun: return 4;
                case WeaponType.Missile: return 5;
                case WeaponType.Plasma: return 6;
                case WeaponType.Bfg: return 7;
                default: return -1;
            }
        }

        /// <summary>
        /// How much a stock weapon spends per shot. Two of the nine do not spend one: the
        /// super shotgun fires two shells and the BFG fires a whole salvo of cells. The
        /// table stores the real number so the runtime can ask a single question
        /// (<c>AmmoUse</c>) and the answer is the vanilla one for a vanilla weapon.
        /// </summary>
        private static int StockAmmoUse(int weapon, WeaponInfo info)
        {
            if (info.Ammo == AmmoType.NoAmmo)
            {
                return 0;
            }

            if ((WeaponType)weapon == WeaponType.SuperShotgun)
            {
                return 2;
            }

            if ((WeaponType)weapon == WeaponType.Bfg)
            {
                return DoomInfo.DeHackEdConst.BfgCellsPerShot;
            }

            return 1;
        }

        public static WeaponDef Get(int index)
        {
            return index >= 0 && index < defs.Count ? defs[index] : null;
        }

        public static string NameOf(int index)
        {
            var def = Get(index);
            return def == null ? "" : def.Name;
        }

        public static bool TryGetIndex(string name, out int index)
        {
            index = -1;

            if (name == null)
            {
                return false;
            }

            return indices.TryGetValue(name, out index);
        }

        /// <summary>
        /// Appends a definition and returns its index.
        ///
        /// Re-registering a stock name replaces that stock entry in place: a mod that redefines
        /// "Pistol" means the player's pistol, not a second pistol that only scripts can reach.
        /// </summary>
        public static int Register(WeaponDef def)
        {
            if (def == null || def.Name == null || def.Name.Length == 0)
            {
                return -1;
            }

            int existing;

            if (indices.TryGetValue(def.Name, out existing))
            {
                defs[existing] = def;
                return existing;
            }

            existing = defs.Count;
            indices.Add(def.Name, existing);
            defs.Add(def);

            return existing;
        }
    }
}