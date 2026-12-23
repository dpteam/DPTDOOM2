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
    /// <summary>One kind of ammunition: the four stock ones, then whatever a mod adds.</summary>
    public sealed class AmmoDef
    {
        public string Name;
        public int MaxAmount;
        public int InitialAmount;

        /// <summary>The actor a pickup spawns, or -1 for an ammo type with no actor.</summary>
        public int ActorType = -1;

        /// <summary>What the pickup says, or null to say nothing new.</summary>
        public string PickupMessage;

        /// <summary>
        /// How much a single pickup gives, one "box" if you will. The stock game keeps this in
        /// <see cref="DoomInfo.AmmoInfos.Clip"/>; a mod's ammo has no vanilla figure, so the
        /// same number lives here and defaults to one for the converter that never sets it.
        /// </summary>
        public int ClipAmount = 1;

        public AmmoDef(string name, int maxAmount, int initialAmount)
        {
            Name = name;
            MaxAmount = maxAmount;
            InitialAmount = initialAmount;
        }
    }

    /// <summary>
    /// The ammo types this run knows: the stock four first, a mod's own after them.
    ///
    /// A DECORATE mod names its ammo ("Clip", "kgShell") rather than numbering it, and the
    /// engine's <see cref="AmmoType"/> is a fixed enum of four. The table keeps the stock order,
    /// so a stock index in a save or a TicCmd means what it always meant, and appends new names:
    /// the same scheme as <see cref="SpriteTable"/>, for the same reason - indices already handed
    /// out must not move.
    ///
    /// An ammo index is stored in <see cref="Player"/>'s arrays and in saves. Values at or past
    /// <see cref="Count"/> mean "this load does not have that ammo"; callers treat them as zero
    /// rather than indexing past the array.
    /// </summary>
    public static class AmmoTable
    {
        private static readonly List<AmmoDef> defs = new List<AmmoDef>();
        private static readonly Dictionary<string, int> indices =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        static AmmoTable()
        {
            ResetToStock();
        }

        public static int Count
        {
            get { return defs.Count; }
        }

        /// <summary>Back to the four stock types. Called once at the start of a load.</summary>
        public static void ResetToStock()
        {
            defs.Clear();
            indices.Clear();

            // The names are the DECORATE ones (AmmoType "Clip" and so on), because that is the
            // vocabulary a mod is written in; the order is the enum's, which is what saves store.
            Register("Clip", DoomInfo.AmmoInfos.Max[(int)AmmoType.Clip],
                     DoomInfo.DeHackEdConst.InitialBullets);
            Register("Shell", DoomInfo.AmmoInfos.Max[(int)AmmoType.Shell], 0);
            Register("Cell", DoomInfo.AmmoInfos.Max[(int)AmmoType.Cell], 0);
            Register("RocketAmmo", DoomInfo.AmmoInfos.Max[(int)AmmoType.Missile], 0);

            // Stock pickup sizes, so GiveAmmo asks the table the same question for every type.
            for (var i = 0; i < (int)AmmoType.Count; i++)
            {
                defs[i].ClipAmount = DoomInfo.AmmoInfos.Clip[i];
            }

            // ZDoom also answers to "Missile" for the rocket ammo class name.
            indices["Missile"] = (int)AmmoType.Missile;
        }

        public static AmmoDef Get(int index)
        {
            return index >= 0 && index < defs.Count ? defs[index] : null;
        }

        public static string NameOf(int index)
        {
            var def = Get(index);
            return def == null ? "" : def.Name;
        }

        public static int MaxOf(int index)
        {
            var def = Get(index);
            return def == null ? 0 : def.MaxAmount;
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
        /// Adds an ammo type if it is new and returns its index, or the existing index.
        ///
        /// A stock name maps to its stock slot, so a mod that redefines "Clip" changes the
        /// maximum of the stock clip rather than creating a second, unreachable clip.
        /// </summary>
        public static int Register(string name, int maxAmount, int initialAmount)
        {
            if (name == null || name.Length == 0)
            {
                return -1;
            }

            int existing;

            if (indices.TryGetValue(name, out existing))
            {
                return existing;
            }

            existing = defs.Count;
            indices.Add(name, existing);
            defs.Add(new AmmoDef(name, maxAmount, initialAmount));

            return existing;
        }
    }
}