//
// Copyright (C) 1993-1996 Id Software, Inc.
// Copyright (C) 2019-2020 Nobuaki Tanaka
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
    public sealed class ItemPickup
    {
        private World world;

        public ItemPickup(World world)
        {
            this.world = world;
        }



        /// <summary>
        /// Give the player the ammo.
        /// </summary>
        /// <param name="ammo">
        /// The ammo as an index into <see cref="AmmoTable"/>: a stock <see cref="AmmoType"/>
        /// or a mod's own type, both cast to the value type.
        /// </param>
        /// <param name="amount">
        /// The number of clip loads, not the individual count (0 = 1/2 clip).
        /// </param>
        /// <returns>
        /// False if the ammo can't be picked up at all.
        /// </returns>
        public bool GiveAmmo(Player player, AmmoType ammo, int amount)
        {
            var ammoIndex = (int)ammo;

            // NoAmmo (the value past the enum) is not an ammo type, and an out-of-range index
            // is ammo this load does not have; both mean "nothing to give" rather than a throw.
            if (ammoIndex < 0 || ammoIndex >= player.MaxAmmo.Length)
            {
                return false;
            }

            if (player.Ammo[ammoIndex] == player.MaxAmmo[ammoIndex])
            {
                return false;
            }

            var def = AmmoTable.Get(ammoIndex);
            var clip = def != null ? def.ClipAmount : 0;

            if (clip <= 0)
            {
                return false;
            }

            if (amount != 0)
            {
                amount *= clip;
            }
            else
            {
                amount = clip / 2;
            }

            if (world.Options.Skill == GameSkill.Baby ||
                world.Options.Skill == GameSkill.Nightmare)
            {
                // Give double ammo in trainer mode, you'll need in nightmare.
                amount <<= 1;
            }

            var oldammo = player.Ammo[ammoIndex];
            player.Ammo[ammoIndex] += amount;

            if (player.Ammo[ammoIndex] > player.MaxAmmo[ammoIndex])
            {
                player.Ammo[ammoIndex] = player.MaxAmmo[ammoIndex];
            }

            // If non zero ammo, don't change up weapons, player was lower on purpose.
            if (oldammo != 0)
            {
                return true;
            }

            // We were down to zero, so select a new weapon.
            // Preferences are not user selectable.
            // A mod's own ammo has no stock preference, which is the default case below.
            switch ((AmmoType)ammoIndex)
            {
                case AmmoType.Clip:
                    if (player.ReadyWeapon == WeaponType.Fist)
                    {
                        if (player.WeaponOwned[(int)WeaponType.Chaingun])
                        {
                            player.PendingWeapon = WeaponType.Chaingun;
                        }
                        else
                        {
                            player.PendingWeapon = WeaponType.Pistol;
                        }
                    }
                    break;

                case AmmoType.Shell:
                    if (player.ReadyWeapon == WeaponType.Fist
                        || player.ReadyWeapon == WeaponType.Pistol)
                    {
                        if (player.WeaponOwned[(int)WeaponType.Shotgun])
                        {
                            player.PendingWeapon = WeaponType.Shotgun;
                        }
                    }
                    break;

                case AmmoType.Cell:
                    if (player.ReadyWeapon == WeaponType.Fist
                        || player.ReadyWeapon == WeaponType.Pistol)
                    {
                        if (player.WeaponOwned[(int)WeaponType.Plasma])
                        {
                            player.PendingWeapon = WeaponType.Plasma;
                        }
                    }
                    break;

                case AmmoType.Missile:
                    if (player.ReadyWeapon == WeaponType.Fist)
                    {
                        if (player.WeaponOwned[(int)WeaponType.Missile])
                        {
                            player.PendingWeapon = WeaponType.Missile;
                        }
                    }
                    break;

                default:
                    break;
            }

            return true;
        }


        private static readonly int bonusAdd = 6;

        /// <summary>
        /// Sprites whose pickup rule this engine does not know, so the notice is printed once.
        ///
        /// A mod's item is touched every tic the player stands on it, and one line per touch would
        /// bury everything else in the log.
        /// </summary>
        private static readonly HashSet<int> unknownPickups = new HashSet<int>();

        /// <summary>
        /// Give the weapon to the player.
        /// </summary>
        /// <param name="dropped">
        /// True if the weapons is dropped by a monster.
        /// </param>
        public bool GiveWeapon(Player player, WeaponType weapon, bool dropped)
        {
            var weaponIndex = (int)weapon;

            if (weaponIndex < 0 || weaponIndex >= player.WeaponOwned.Length)
            {
                // A weapon number this load does not have; nothing to give.
                return false;
            }

            var def = WeaponTable.Get(weaponIndex);
            var ammoIndex = def == null ? -1 : def.AmmoType;

            if (world.Options.NetGame && (world.Options.Deathmatch != 2) && !dropped)
            {
                // Leave placed weapons forever on net games.
                if (player.WeaponOwned[weaponIndex])
                {
                    return false;
                }

                player.BonusCount += bonusAdd;
                player.WeaponOwned[weaponIndex] = true;

                if (world.Options.Deathmatch != 0)
                {
                    GiveAmmo(player, (AmmoType)ammoIndex, 5);
                }
                else
                {
                    GiveAmmo(player, (AmmoType)ammoIndex, 2);
                }

                player.PendingWeapon = weapon;

                if (player == world.ConsolePlayer)
                {
                    world.StartSound(player.Mobj, Sfx.WPNUP, SfxType.Misc);
                }

                return false;
            }

            bool gaveAmmo;
            if (ammoIndex >= 0)
            {
                // Give one clip with a dropped weapon, two clips with a found weapon.
                if (dropped)
                {
                    gaveAmmo = GiveAmmo(player, (AmmoType)ammoIndex, 1);
                }
                else
                {
                    gaveAmmo = GiveAmmo(player, (AmmoType)ammoIndex, 2);
                }
            }
            else
            {
                gaveAmmo = false;
            }

            bool gaveWeapon;
            if (player.WeaponOwned[weaponIndex])
            {
                gaveWeapon = false;
            }
            else
            {
                gaveWeapon = true;
                player.WeaponOwned[weaponIndex] = true;
                player.PendingWeapon = weapon;
            }

            return (gaveWeapon || gaveAmmo);
        }


        /// <summary>
        /// Give the health point to the player.
        /// </summary>
        /// <returns>
        /// False if the health point isn't needed at all.
        /// </returns>
        private bool GiveHealth(Player player, int amount)
        {
            if (player.Health >= DoomInfo.DeHackEdConst.InitialHealth)
            {
                return false;
            }

            player.Health += amount;
            if (player.Health > DoomInfo.DeHackEdConst.InitialHealth)
            {
                player.Health = DoomInfo.DeHackEdConst.InitialHealth;
            }

            player.Mobj.Health = player.Health;

            return true;
        }


        /// <summary>
        /// Give the armor to the player.
        /// </summary>
        /// <returns>
        /// Returns false if the armor is worse than the current armor.
        /// </returns>
        private bool GiveArmor(Player player, int type)
        {
            var hits = type * 100;

            if (player.ArmorPoints >= hits)
            {
                // Don't pick up.
                return false;
            }

            player.ArmorType = type;
            player.ArmorPoints = hits;

            return true;
        }


        /// <summary>
        /// Give the card to the player.
        /// </summary>
        private void GiveCard(Player player, CardType card)
        {
            if (player.Cards[(int)card])
            {
                return;
            }

            player.BonusCount = bonusAdd;
            player.Cards[(int)card] = true;

            // Shared keys: the whole team gets it.
            //
            // Vanilla Doom already leaves the keycard on its spot in a network
            // game, so the other player can walk over and pick it up too. That
            // works when the second player is nearby and fails the moment one
            // player takes the key through a door and the other is on the far
            // side of the map. Handing it to the team removes the deadlock
            // without changing anything about the key itself: it still stays on
            // the floor and is still picked up individually in single player.
            if (world.Options.SharedKeys && world.Options.NetGame)
            {
                var count = world.Options.Players.Length;

                for (var i = 0; i < count; i++)
                {
                    var other = world.Options.Players[i];

                    if (other == null || other == player || !other.InGame)
                    {
                        continue;
                    }

                    if (!other.Cards[(int)card])
                    {
                        other.Cards[(int)card] = true;
                        other.BonusCount = bonusAdd;
                        other.SendMessage(CardMessage(card));
                    }
                }
            }
        }


        private static DoomString CardMessage(CardType card)
        {
            switch (card)
            {
                case CardType.BlueCard: return DoomInfo.Strings.GOTBLUECARD;
                case CardType.YellowCard: return DoomInfo.Strings.GOTYELWCARD;
                case CardType.RedCard: return DoomInfo.Strings.GOTREDCARD;
                case CardType.BlueSkull: return DoomInfo.Strings.GOTBLUESKUL;
                case CardType.YellowSkull: return DoomInfo.Strings.GOTYELWSKUL;
                default: return DoomInfo.Strings.GOTREDSKULL;
            }
        }

        /// <summary>
        /// Give the power up to the player.
        /// </summary>
        /// <returns>
        /// False if the power up is not necessary.
        /// </returns>
        private bool GivePower(Player player, PowerType type)
        {
            if (type == PowerType.Invulnerability)
            {
                player.Powers[(int)type] = DoomInfo.PowerDuration.Invulnerability;
                return true;
            }

            if (type == PowerType.Invisibility)
            {
                player.Powers[(int)type] = DoomInfo.PowerDuration.Invisibility;
                player.Mobj.Flags |= MobjFlags.Shadow;
                return true;
            }

            if (type == PowerType.Infrared)
            {
                player.Powers[(int)type] = DoomInfo.PowerDuration.Infrared;
                return true;
            }

            if (type == PowerType.IronFeet)
            {
                player.Powers[(int)type] = DoomInfo.PowerDuration.IronFeet;
                return true;
            }

            if (type == PowerType.Strength)
            {
                GiveHealth(player, 100);
                player.Powers[(int)type] = 1;
                return true;
            }

            if (player.Powers[(int)type] != 0)
            {
                // Already got it.
                return false;
            }

            player.Powers[(int)type] = 1;

            return true;
        }


        /// <summary>
        /// Handles a pickup that is a mod's weapon or ammo, by its actor type.
        ///
        /// Returns 1 when the item was given and should be removed, 0 when it is a known custom
        /// item but the player already has all of it (so it stays), and -1 when the actor is not
        /// a custom weapon or ammo at all (so the caller falls through to the sprite switch).
        /// </summary>
        private int TryGiveCustom(Player player, Mobj special, out Sfx sound)
        {
            sound = Sfx.ITEMUP;

            for (var i = (int)WeaponType.Count; i < WeaponTable.Count; i++)
            {
                var def = WeaponTable.Get(i);

                if (def == null || def.ActorType < 0 || special.Type != (MobjType)def.ActorType)
                {
                    continue;
                }

                var gave = GiveWeapon(player, (WeaponType)i, (special.Flags & MobjFlags.Dropped) != 0);

                if (gave && def.PickupMessage != null && def.PickupMessage.Length > 0)
                {
                    player.SendMessage(def.PickupMessage);
                }

                sound = Sfx.WPNUP;
                return gave ? 1 : 0;
            }

            for (var i = (int)AmmoType.Count; i < AmmoTable.Count; i++)
            {
                var def = AmmoTable.Get(i);

                if (def == null || def.ActorType < 0 || special.Type != (MobjType)def.ActorType)
                {
                    continue;
                }

                var gave = GiveAmmo(player, (AmmoType)i, 1);

                if (gave && def.PickupMessage != null && def.PickupMessage.Length > 0)
                {
                    player.SendMessage(def.PickupMessage);
                }

                return gave ? 1 : 0;
            }

            return -1;
        }

        /// <summary>
        /// Check for item pickup.
        /// </summary>
        public void TouchSpecialThing(Mobj special, Mobj toucher)
        {
            var delta = special.Z - toucher.Z;

            if (delta > toucher.Height || delta < Fixed.FromInt(-8))
            {
                // Out of reach.
                return;
            }

            var sound = Sfx.ITEMUP;
            var player = toucher.Player;

            // Dead thing touching.
            // Can happen with a sliding player corpse.
            if (toucher.Health <= 0)
            {
                return;
            }

            // A mod's own weapon or ammo is identified by the actor it is, not by a sprite rule:
            // the DECORATE class name is what the WeaponTable and AmmoTable are keyed on, and the
            // map object's type is that name resolved to a number. Anything that matches is
            // handled here - the sprite switch below is only for the vanilla items, and a custom
            // item the player already has stays in the world instead of falling into "unknown".
            var customResult = TryGiveCustom(player, special, out sound);

            if (customResult >= 0)
            {
                if (customResult == 1)
                {
                    if ((special.Flags & MobjFlags.CountItem) != 0)
                    {
                        player.ItemCount++;
                    }

                    world.ThingAllocation.RemoveMobj(special);

                    player.BonusCount += bonusAdd;

                    if (player == world.ConsolePlayer)
                    {
                        world.StartSound(player.Mobj, sound, SfxType.Misc);
                    }
                }

                return;
            }

            // Identify by sprite.
            switch (special.Sprite)
            {
                // Armor.
                case Sprite.ARM1:
                    if (!GiveArmor(player, DoomInfo.DeHackEdConst.GreenArmorClass))
                    {
                        return;
                    }
                    player.SendMessage(DoomInfo.Strings.GOTARMOR);
                    break;

                case Sprite.ARM2:
                    if (!GiveArmor(player, DoomInfo.DeHackEdConst.BlueArmorClass))
                    {
                        return;
                    }
                    player.SendMessage(DoomInfo.Strings.GOTMEGA);
                    break;

                // Bonus items.
                case Sprite.BON1:
                    // Can go over 100%.
                    player.Health++;
                    if (player.Health > DoomInfo.DeHackEdConst.MaxHealth)
                    {
                        player.Health = DoomInfo.DeHackEdConst.MaxHealth;
                    }
                    player.Mobj.Health = player.Health;
                    player.SendMessage(DoomInfo.Strings.GOTHTHBONUS);
                    break;

                case Sprite.BON2:
                    // Can go over 100%.
                    player.ArmorPoints++;
                    if (player.ArmorPoints > DoomInfo.DeHackEdConst.MaxArmor)
                    {
                        player.ArmorPoints = DoomInfo.DeHackEdConst.MaxArmor;
                    }
                    if (player.ArmorType == 0)
                    {
                        player.ArmorType = DoomInfo.DeHackEdConst.GreenArmorClass;
                    }
                    player.SendMessage(DoomInfo.Strings.GOTARMBONUS);
                    break;

                case Sprite.SOUL:
                    player.Health += DoomInfo.DeHackEdConst.SoulsphereHealth;
                    if (player.Health > DoomInfo.DeHackEdConst.MaxSoulsphere)
                    {
                        player.Health = DoomInfo.DeHackEdConst.MaxSoulsphere;
                    }
                    player.Mobj.Health = player.Health;
                    player.SendMessage(DoomInfo.Strings.GOTSUPER);
                    sound = Sfx.GETPOW;
                    break;

                case Sprite.MEGA:
                    if (world.Options.GameMode != GameMode.Commercial)
                    {
                        return;
                    }

                    player.Health = DoomInfo.DeHackEdConst.MegasphereHealth;
                    player.Mobj.Health = player.Health;
                    GiveArmor(player, DoomInfo.DeHackEdConst.BlueArmorClass);
                    player.SendMessage(DoomInfo.Strings.GOTMSPHERE);
                    sound = Sfx.GETPOW;
                    break;

                // Cards.
                // Leave cards for everyone.
                case Sprite.BKEY:
                    if (!player.Cards[(int)CardType.BlueCard])
                    {
                        player.SendMessage(DoomInfo.Strings.GOTBLUECARD);
                    }
                    GiveCard(player, CardType.BlueCard);
                    if (!world.Options.NetGame)
                    {
                        break;
                    }
                    return;

                case Sprite.YKEY:
                    if (!player.Cards[(int)CardType.YellowCard])
                    {
                        player.SendMessage(DoomInfo.Strings.GOTYELWCARD);
                    }
                    GiveCard(player, CardType.YellowCard);
                    if (!world.Options.NetGame)
                    {
                        break;
                    }
                    return;

                case Sprite.RKEY:
                    if (!player.Cards[(int)CardType.RedCard])
                    {
                        player.SendMessage(DoomInfo.Strings.GOTREDCARD);
                    }
                    GiveCard(player, CardType.RedCard);
                    if (!world.Options.NetGame)
                    {
                        break;
                    }
                    return;

                case Sprite.BSKU:
                    if (!player.Cards[(int)CardType.BlueSkull])
                    {
                        player.SendMessage(DoomInfo.Strings.GOTBLUESKUL);
                    }
                    GiveCard(player, CardType.BlueSkull);
                    if (!world.Options.NetGame)
                    {
                        break;
                    }
                    return;

                case Sprite.YSKU:
                    if (!player.Cards[(int)CardType.YellowSkull])
                    {
                        player.SendMessage(DoomInfo.Strings.GOTYELWSKUL);
                    }
                    GiveCard(player, CardType.YellowSkull);
                    if (!world.Options.NetGame)
                    {
                        break;
                    }
                    return;

                case Sprite.RSKU:
                    if (!player.Cards[(int)CardType.RedSkull])
                    {
                        player.SendMessage(DoomInfo.Strings.GOTREDSKULL);
                    }
                    GiveCard(player, CardType.RedSkull);
                    if (!world.Options.NetGame)
                    {
                        break;
                    }
                    return;

                // Medikits, heals.
                case Sprite.STIM:
                    if (!GiveHealth(player, 10))
                    {
                        return;
                    }
                    player.SendMessage(DoomInfo.Strings.GOTSTIM);
                    break;

                case Sprite.MEDI:
                    if (!GiveHealth(player, 25))
                    {
                        return;
                    }
                    if (player.Health < 25)
                    {
                        player.SendMessage(DoomInfo.Strings.GOTMEDINEED);
                    }
                    else
                    {
                        player.SendMessage(DoomInfo.Strings.GOTMEDIKIT);
                    }
                    break;


                // Power ups.
                case Sprite.PINV:
                    if (!GivePower(player, PowerType.Invulnerability))
                    {
                        return;
                    }
                    player.SendMessage(DoomInfo.Strings.GOTINVUL);
                    sound = Sfx.GETPOW;
                    break;

                case Sprite.PSTR:
                    if (!GivePower(player, PowerType.Strength))
                    {
                        return;
                    }
                    player.SendMessage(DoomInfo.Strings.GOTBERSERK);
                    if (player.ReadyWeapon != WeaponType.Fist)
                    {
                        player.PendingWeapon = WeaponType.Fist;
                    }
                    sound = Sfx.GETPOW;
                    break;

                case Sprite.PINS:
                    if (!GivePower(player, PowerType.Invisibility))
                    {
                        return;
                    }
                    player.SendMessage(DoomInfo.Strings.GOTINVIS);
                    sound = Sfx.GETPOW;
                    break;

                case Sprite.SUIT:
                    if (!GivePower(player, PowerType.IronFeet))
                    {
                        return;
                    }
                    player.SendMessage(DoomInfo.Strings.GOTSUIT);
                    sound = Sfx.GETPOW;
                    break;

                case Sprite.PMAP:
                    if (!GivePower(player, PowerType.AllMap))
                    {
                        return;
                    }
                    player.SendMessage(DoomInfo.Strings.GOTMAP);
                    sound = Sfx.GETPOW;
                    break;

                case Sprite.PVIS:
                    if (!GivePower(player, PowerType.Infrared))
                    {
                        return;
                    }
                    player.SendMessage(DoomInfo.Strings.GOTVISOR);
                    sound = Sfx.GETPOW;
                    break;

                // Ammo.
                case Sprite.CLIP:
                    if ((special.Flags & MobjFlags.Dropped) != 0)
                    {
                        if (!GiveAmmo(player, AmmoType.Clip, 0))
                        {
                            return;
                        }
                    }
                    else
                    {
                        if (!GiveAmmo(player, AmmoType.Clip, 1))
                        {
                            return;
                        }
                    }
                    player.SendMessage(DoomInfo.Strings.GOTCLIP);
                    break;

                case Sprite.AMMO:
                    if (!GiveAmmo(player, AmmoType.Clip, 5))
                    {
                        return;
                    }
                    player.SendMessage(DoomInfo.Strings.GOTCLIPBOX);
                    break;

                case Sprite.ROCK:
                    if (!GiveAmmo(player, AmmoType.Missile, 1))
                    {
                        return;
                    }
                    player.SendMessage(DoomInfo.Strings.GOTROCKET);
                    break;

                case Sprite.BROK:
                    if (!GiveAmmo(player, AmmoType.Missile, 5))
                    {
                        return;
                    }
                    player.SendMessage(DoomInfo.Strings.GOTROCKBOX);
                    break;

                case Sprite.CELL:
                    if (!GiveAmmo(player, AmmoType.Cell, 1))
                    {
                        return;
                    }
                    player.SendMessage(DoomInfo.Strings.GOTCELL);
                    break;

                case Sprite.CELP:
                    if (!GiveAmmo(player, AmmoType.Cell, 5))
                    {
                        return;
                    }
                    player.SendMessage(DoomInfo.Strings.GOTCELLBOX);
                    break;

                case Sprite.SHEL:
                    if (!GiveAmmo(player, AmmoType.Shell, 1))
                    {
                        return;
                    }
                    player.SendMessage(DoomInfo.Strings.GOTSHELLS);
                    break;

                case Sprite.SBOX:
                    if (!GiveAmmo(player, AmmoType.Shell, 5))
                    {
                        return;
                    }
                    player.SendMessage(DoomInfo.Strings.GOTSHELLBOX);
                    break;

                case Sprite.BPAK:
                    if (!player.Backpack)
                    {
                        for (var i = 0; i < (int)AmmoType.Count; i++)
                        {
                            player.MaxAmmo[i] *= 2;
                        }
                        player.Backpack = true;
                    }
                    for (var i = 0; i < (int)AmmoType.Count; i++)
                    {
                        GiveAmmo(player, (AmmoType)i, 1);
                    }
                    player.SendMessage(DoomInfo.Strings.GOTBACKPACK);
                    break;

                // Weapons.
                case Sprite.BFUG:
                    if (!GiveWeapon(player, WeaponType.Bfg, false))
                    {
                        return;
                    }
                    player.SendMessage(DoomInfo.Strings.GOTBFG9000);
                    sound = Sfx.WPNUP;
                    break;

                case Sprite.MGUN:
                    if (!GiveWeapon(player, WeaponType.Chaingun, (special.Flags & MobjFlags.Dropped) != 0))
                    {
                        return;
                    }
                    player.SendMessage(DoomInfo.Strings.GOTCHAINGUN);
                    sound = Sfx.WPNUP;
                    break;

                case Sprite.CSAW:
                    if (!GiveWeapon(player, WeaponType.Chainsaw, false))
                    {
                        return;
                    }
                    player.SendMessage(DoomInfo.Strings.GOTCHAINSAW);
                    sound = Sfx.WPNUP;
                    break;

                case Sprite.LAUN:
                    if (!GiveWeapon(player, WeaponType.Missile, false))
                    {
                        return;
                    }
                    player.SendMessage(DoomInfo.Strings.GOTLAUNCHER);
                    sound = Sfx.WPNUP;
                    break;

                case Sprite.PLAS:
                    if (!GiveWeapon(player, WeaponType.Plasma, false))
                    {
                        return;
                    }
                    player.SendMessage(DoomInfo.Strings.GOTPLASMA);
                    sound = Sfx.WPNUP;
                    break;

                case Sprite.SHOT:
                    if (!GiveWeapon(player, WeaponType.Shotgun, (special.Flags & MobjFlags.Dropped) != 0))
                    {
                        return;
                    }
                    player.SendMessage(DoomInfo.Strings.GOTSHOTGUN);
                    sound = Sfx.WPNUP;
                    break;

                case Sprite.SGN2:
                    if (!GiveWeapon(player, WeaponType.SuperShotgun, (special.Flags & MobjFlags.Dropped) != 0))
                    {
                        return;
                    }
                    player.SendMessage(DoomInfo.Strings.GOTSHOTGUN2);
                    sound = Sfx.WPNUP;
                    break;

                default:
                    // A mod's own pickup. The engine identifies an item by the sprite it uses, and
                    // a sprite with no rule is not an error - it is an item this engine cannot
                    // describe. Leaving it in the world is honest; removing it would give nothing
                    // and look like a bug, and throwing from inside the movement code would take
                    // the whole game down over a health potion.
                    //
                    // Said once per sprite: touching an item is tested every tic the player stands
                    // on it, so a line per touch would flood the log with one item.
                    if (unknownPickups.Add((int)special.Sprite))
                    {
                        ConsoleUi.Detail("pickup sprite " + SpriteTable.NameOf((int)special.Sprite) +
                                         " has no rule in this engine; that item stays where it is");
                    }

                    return;
            }

            if ((special.Flags & MobjFlags.CountItem) != 0)
            {
                player.ItemCount++;
            }

            world.ThingAllocation.RemoveMobj(special);

            player.BonusCount += bonusAdd;

            if (player == world.ConsolePlayer)
            {
                world.StartSound(player.Mobj, sound, SfxType.Misc);
            }
        }
    }
}
