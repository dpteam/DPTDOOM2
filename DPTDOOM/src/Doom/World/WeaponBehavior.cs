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

namespace DPTDOOM
{
    public sealed class WeaponBehavior
    {
        public static readonly Fixed MeleeRange = Fixed.FromInt(64);
        public static readonly Fixed MissileRange = Fixed.FromInt(32 * 64);

        public static readonly Fixed WeaponTop = Fixed.FromInt(32);
        public static readonly Fixed WeaponBottom = Fixed.FromInt(128);

        private static readonly Fixed RaiseSpeed = Fixed.FromInt(6);
        private static readonly Fixed LowerSpeed = Fixed.FromInt(6);

        private World world;

        private Fixed currentBulletSlope;


        public WeaponBehavior(World world)
        {
            this.world = world;
        }


        public void Light0(Player player)
        {
            player.ExtraLight = 0;
        }


        public void WeaponReady(Player player, PlayerSpriteDef psp)
        {
            var pb = world.PlayerBehavior;

            // Get out of attack state.
            if (player.Mobj.State == DoomInfo.States[(int)MobjState.PlayAtk1] ||
                player.Mobj.State == DoomInfo.States[(int)MobjState.PlayAtk2])
            {
                player.Mobj.SetState(MobjState.Play);
            }

            if (player.ReadyWeapon == WeaponType.Chainsaw &&
                psp.State == DoomInfo.States[(int)MobjState.Saw])
            {
                world.StartSound(player.Mobj, Sfx.SAWIDL, SfxType.Weapon);
            }

            // Check for weapon change.
            // If player is dead, put the weapon away.
            if (player.PendingWeapon != WeaponType.NoChange || player.Health == 0)
            {
                // Change weapon.
                // Pending weapon should allready be validated.
                var def = WeaponTable.Get((int)player.ReadyWeapon);
                var newState = def != null ? def.DownState : MobjState.Null;
                pb.SetPlayerSprite(player, PlayerSprite.Weapon, newState);
                return;
            }

            // Check for fire.
            // The missile launcher and bfg do not auto fire.
            if ((player.Cmd.Buttons & TicCmdButtons.Attack) != 0)
            {
                if (!player.AttackDown ||
                    (player.ReadyWeapon != WeaponType.Missile && player.ReadyWeapon != WeaponType.Bfg))
                {
                    player.AttackDown = true;
                    FireWeapon(player);
                    return;
                }
            }
            else
            {
                player.AttackDown = false;
            }

            // Bob the weapon based on movement speed.
            var angle = (128 * player.Mobj.World.LevelTime) & Trig.FineMask;
            psp.Sx = Fixed.One + player.Bob * Trig.Cos(angle);

            angle &= Trig.FineAngleCount / 2 - 1;
            psp.Sy = WeaponTop + player.Bob * Trig.Sin(angle);
        }


        private static int AmmoPerShot(Player player)
        {
            // The stock numbers live in the WeaponTable (super shotgun fires two shells, the BFG
            // a whole salvo), so a converted weapon spends what its AmmoUse says and a stock
            // weapon spends what vanilla spent, from the same single question.
            var def = WeaponTable.Get((int)player.ReadyWeapon);
            return def == null ? 0 : def.AmmoUse;
        }

        private bool CheckAmmo(Player player)
        {
            var def = WeaponTable.Get((int)player.ReadyWeapon);
            var ammoIndex = def == null ? -1 : def.AmmoType;
            var count = def == null ? 0 : def.AmmoUse;

            // Some do not need ammunition anyway.
            // Return if current ammunition sufficient.
            if (ammoIndex < 0 || ammoIndex >= player.Ammo.Length ||
                player.Ammo[ammoIndex] >= count)
            {
                return true;
            }

            // Out of ammo, pick a weapon to change to.
            // Preferences are set here.
            do
            {
                if (player.WeaponOwned[(int)WeaponType.Plasma] &&
                    player.Ammo[(int)AmmoType.Cell] > 0 &&
                    world.Options.GameMode != GameMode.Shareware)
                {
                    player.PendingWeapon = WeaponType.Plasma;
                }
                else if (player.WeaponOwned[(int)WeaponType.SuperShotgun] &&
                    player.Ammo[(int)AmmoType.Shell] > 2 &&
                    world.Options.GameMode == GameMode.Commercial)
                {
                    player.PendingWeapon = WeaponType.SuperShotgun;
                }
                else if (player.WeaponOwned[(int)WeaponType.Chaingun] &&
                    player.Ammo[(int)AmmoType.Clip] > 0)
                {
                    player.PendingWeapon = WeaponType.Chaingun;
                }
                else if (player.WeaponOwned[(int)WeaponType.Shotgun] &&
                    player.Ammo[(int)AmmoType.Shell] > 0)
                {
                    player.PendingWeapon = WeaponType.Shotgun;
                }
                else if (player.Ammo[(int)AmmoType.Clip] > 0)
                {
                    player.PendingWeapon = WeaponType.Pistol;
                }
                else if (player.WeaponOwned[(int)WeaponType.Chainsaw])
                {
                    player.PendingWeapon = WeaponType.Chainsaw;
                }
                else if (player.WeaponOwned[(int)WeaponType.Missile] &&
                    player.Ammo[(int)AmmoType.Missile] > 0)
                {
                    player.PendingWeapon = WeaponType.Missile;
                }
                else if (player.WeaponOwned[(int)WeaponType.Bfg] &&
                    player.Ammo[(int)AmmoType.Cell] > DoomInfo.DeHackEdConst.BfgCellsPerShot &&
                    world.Options.GameMode != GameMode.Shareware)
                {
                    player.PendingWeapon = WeaponType.Bfg;
                }
                else
                {
                    // If everything fails.
                    player.PendingWeapon = WeaponType.Fist;
                }

            } while (player.PendingWeapon == WeaponType.NoChange);

            // Now set appropriate weapon overlay.
            world.PlayerBehavior.SetPlayerSprite(
                player,
                PlayerSprite.Weapon,
                def != null ? def.DownState : MobjState.Null);

            return false;
        }

        /// <summary>
        /// A_FireBullets: the player's burst of hitscan bullets.
        ///
        /// Two things here are the original's and look like accidents until they are written down:
        ///
        ///  - the default range is **8192**, four times the monster's 2048. GZDoom widened it for
        ///    players on purpose, and using the monster range would make a mod's pistol fall short
        ///    of what it hits in ZDoom;
        ///  - a **single** bullet with no refire fires down the actor's exact facing, with **no
        ///    spread at all** - the spread only applies to a volley or to a refire. Collapsing the
        ///    two paths would make every one-bullet weapon randomly inaccurate.
        /// </summary>
        public void FireBullets(Mobj actor, Fixed spreadXY, Fixed spreadZ, int numBullets,
                                int damage, MobjType puffType, int flags, Fixed range)
        {
            if (actor.Player == null)
            {
                // ZDoom's A_FireBullets is a player action; a monster running it does nothing.
                return;
            }

            if ((flags & FireBulletsFlags.UseAmmo) != 0 &&
                !TryUseCustomProjectileAmmo(actor.Player))
            {
                return;
            }

            if (range.Data == 0)
            {
                range = PlayerMissileRange;
            }

            var angle = actor.Angle;
            var slope = Fixed.Zero;

            if ((flags & FireBulletsFlags.NoPitch) == 0)
            {
                slope = world.Hitscan.AimLineAttack(actor, angle, range);
            }

            var noRandom = (flags & FireBulletsFlags.NoRandom) != 0;
            var noRandomPuffZ = (flags & FireBulletsFlags.NoRandomPuffZ) != 0;
            var explicitAngle = (flags & FireBulletsFlags.ExplicitAngle) != 0;

            if (numBullets == 0 || (numBullets == 1 && actor.Player.Refire == 0))
            {
                // The single-shot path: no spread, one damage roll.
                var shot = damage;

                if (!noRandom)
                {
                    shot *= world.Random.Next() % 3 + 1;
                }

                world.Hitscan.LineAttack(actor, angle, range, slope, shot, puffType, noRandomPuffZ);
                return;
            }

            world.MonsterBehavior.BulletVolley(actor, angle, slope, spreadXY, spreadZ, numBullets,
                damage, puffType, range, explicitAngle, noRandom, noRandomPuffZ);
        }

        /// <summary>
        /// GZDoom's PLAYERMISSILERANGE. Not the same as <see cref="MissileRange"/>: that one is the
        /// monster range, and the player's is deliberately four times longer.
        /// </summary>
        public static readonly Fixed PlayerMissileRange = Fixed.FromInt(8192);

        /// <summary>
        /// Spends one shot for a converted DECORATE projectile/grenade action. Unlike CheckAmmo,
        /// running dry does not lower or switch the weapon: the action simply declines to fire.
        /// </summary>
        public bool TryUseCustomProjectileAmmo(Player player)
        {
            var def = WeaponTable.Get((int)player.ReadyWeapon);
            var ammoIndex = def == null ? -1 : def.AmmoType;
            var count = def == null ? 0 : def.AmmoUse;

            if (ammoIndex < 0 || ammoIndex >= player.Ammo.Length)
            {
                return true;
            }

            if (player.Ammo[ammoIndex] < count)
            {
                return false;
            }

            player.Ammo[ammoIndex] -= count;
            return true;
        }


        private void RecursiveSound(Sector sec, int soundblocks, Mobj soundtarget, int validCount)
        {
            // Wake up all monsters in this sector.
            if (sec.ValidCount == validCount && sec.SoundTraversed <= soundblocks + 1)
            {
                // Already flooded.
                return;
            }

            sec.ValidCount = validCount;
            sec.SoundTraversed = soundblocks + 1;
            sec.SoundTarget = soundtarget;

            var mc = world.MapCollision;

            for (var i = 0; i < sec.Lines.Length; i++)
            {
                var check = sec.Lines[i];
                if ((check.Flags & LineFlags.TwoSided) == 0)
                {
                    continue;
                }

                mc.LineOpening(check);

                if (mc.OpenRange <= Fixed.Zero)
                {
                    // Closed door.
                    continue;
                }

                Sector other;
                if (check.FrontSide.Sector == sec)
                {
                    other = check.BackSide.Sector;
                }
                else
                {
                    other = check.FrontSide.Sector;
                }

                if ((check.Flags & LineFlags.SoundBlock) != 0)
                {
                    if (soundblocks == 0)
                    {
                        RecursiveSound(other, 1, soundtarget, validCount);
                    }
                }
                else
                {
                    RecursiveSound(other, soundblocks, soundtarget, validCount);
                }
            }
        }


        public void NoiseAlert(Mobj target, Mobj emmiter)
        {
            RecursiveSound(
                emmiter.Subsector.Sector,
                0,
                target,
                world.GetNewValidCount());
        }


        private void FireWeapon(Player player)
        {
            if (!CheckAmmo(player))
            {
                return;
            }

            player.Mobj.SetState(MobjState.PlayAtk1);

            var def = WeaponTable.Get((int)player.ReadyWeapon);
            var newState = def != null ? def.AttackState : MobjState.Null;
            world.PlayerBehavior.SetPlayerSprite(player, PlayerSprite.Weapon, newState);

            NoiseAlert(player.Mobj, player.Mobj);
        }


        /// <summary>Whether the current weapon still has ammo for a shot.</summary>
        private static bool HasAmmo(Player player)
        {
            var def = WeaponTable.Get((int)player.ReadyWeapon);
            var ammoIndex = def == null ? -1 : def.AmmoType;
            var count = def == null ? 0 : def.AmmoUse;

            return ammoIndex < 0 || ammoIndex >= player.Ammo.Length ||
                   player.Ammo[ammoIndex] >= count;
        }


        public void Lower(Player player, PlayerSpriteDef psp)
        {
            Lower(player, psp, LowerSpeed.ToIntFloor());
        }


        public void Lower(Player player, PlayerSpriteDef psp, int speed)
        {
            psp.Sy += Fixed.FromInt(speed);

            // Is already down.
            if (psp.Sy < WeaponBottom)
            {
                return;
            }

            // Player is dead.
            if (player.PlayerState == PlayerState.Dead)
            {
                psp.Sy = WeaponBottom;

                // don't bring weapon back up
                return;
            }

            var pb = world.PlayerBehavior;

            // The old weapon has been lowered off the screen,
            // so change the weapon and start raising it.
            if (player.Health == 0)
            {
                // Player is dead, so keep the weapon off screen.
                pb.SetPlayerSprite(player, PlayerSprite.Weapon, MobjState.Null);
                return;
            }

            if (player.PendingWeapon != WeaponType.NoChange)
            {
                player.ReadyWeapon = player.PendingWeapon;

                pb.BringUpWeapon(player);
            }
            else
            {
                // No weapon is waiting to come up (a mod sent A_Lower without a pending
                // change), so just sit in the ready state.
                var def = WeaponTable.Get((int)player.ReadyWeapon);
                pb.SetPlayerSprite(player, PlayerSprite.Weapon,
                    def != null ? def.ReadyState : MobjState.Null);
            }
        }


        public void Raise(Player player, PlayerSpriteDef psp)
        {
            Raise(player, psp, RaiseSpeed.ToIntFloor());
        }


        public void Raise(Player player, PlayerSpriteDef psp, int speed)
        {
            psp.Sy -= Fixed.FromInt(speed);

            if (psp.Sy > WeaponTop)
            {
                return;
            }

            psp.Sy = WeaponTop;

            // The weapon has been raised all the way, so change to the ready state.
            var def = WeaponTable.Get((int)player.ReadyWeapon);
            var newState = def != null ? def.ReadyState : MobjState.Null;

            world.PlayerBehavior.SetPlayerSprite(player, PlayerSprite.Weapon, newState);
        }


        public void Punch(Player player)
        {
            var random = world.Random;

            var damage = (random.Next() % 10 + 1) << 1;

            if (player.Powers[(int)PowerType.Strength] != 0)
            {
                damage *= 10;
            }

            var hs = world.Hitscan;

            var angle = player.Mobj.Angle;
            angle += new Angle((random.Next() - random.Next()) << 18);

            var slope = hs.AimLineAttack(player.Mobj, angle, MeleeRange);
            hs.LineAttack(player.Mobj, angle, MeleeRange, slope, damage);

            // Turn to face target.
            if (hs.LineTarget != null)
            {
                world.StartSound(player.Mobj, Sfx.PUNCH, SfxType.Weapon);

                player.Mobj.Angle = Geometry.PointToAngle(
                    player.Mobj.X, player.Mobj.Y,
                    hs.LineTarget.X, hs.LineTarget.Y);
            }
        }


        public void Saw(Player player)
        {
            var damage = 2 * (world.Random.Next() % 10 + 1);

            var random = world.Random;

            var attackAngle = player.Mobj.Angle;
            attackAngle += new Angle((random.Next() - random.Next()) << 18);

            var hs = world.Hitscan;

            // Use MeleeRange + Fixed.Epsilon so that the puff doesn't skip the flash.
            var slope = hs.AimLineAttack(player.Mobj, attackAngle, MeleeRange + Fixed.Epsilon);
            hs.LineAttack(player.Mobj, attackAngle, MeleeRange + Fixed.Epsilon, slope, damage);

            if (hs.LineTarget == null)
            {
                world.StartSound(player.Mobj, Sfx.SAWFUL, SfxType.Weapon);
                return;
            }

            world.StartSound(player.Mobj, Sfx.SAWHIT, SfxType.Weapon);

            // Turn to face target.
            var targetAngle = Geometry.PointToAngle(
                player.Mobj.X, player.Mobj.Y,
                hs.LineTarget.X, hs.LineTarget.Y);

            if (targetAngle - player.Mobj.Angle > Angle.Ang180)
            {
                // The code below is based on Mocha Doom's implementation.
                // It is still unclear for me why this code works like the original verion...
                if ((int)(targetAngle - player.Mobj.Angle).Data < -Angle.Ang90.Data / 20)
                {
                    player.Mobj.Angle = targetAngle + Angle.Ang90 / 21;
                }
                else
                {
                    player.Mobj.Angle -= Angle.Ang90 / 20;
                }
            }
            else
            {
                if (targetAngle - player.Mobj.Angle > Angle.Ang90 / 20)
                {
                    player.Mobj.Angle = targetAngle - Angle.Ang90 / 21;
                }
                else
                {
                    player.Mobj.Angle += Angle.Ang90 / 20;
                }
            }

            player.Mobj.Flags |= MobjFlags.JustAttacked;
        }


        public void ReFire(Player player)
        {
            ReFire(player, null, MobjState.Null);
        }


        /// <summary>
        /// A_ReFire: fire again while the button is held, otherwise settle down.
        ///
        /// A <paramref name="labelState"/> is where a mod's own re-fire jumps to; the default
        /// (MobjState.Null) is the vanilla behaviour of firing the weapon's own attack state.
        /// The vanilla path is untouched so a stock weapon behaves bit for bit as before.
        /// </summary>
        public void ReFire(Player player, PlayerSpriteDef psp, MobjState labelState)
        {
            // Check for fire.
            // If a weaponchange is pending, let it go through instead.
            if ((player.Cmd.Buttons & TicCmdButtons.Attack) != 0 &&
                player.PendingWeapon == WeaponType.NoChange &&
                player.Health != 0)
            {
                if (labelState != MobjState.Null && HasAmmo(player))
                {
                    player.Refire++;
                    world.PlayerBehavior.SetPlayerSprite(player, PlayerSprite.Weapon, labelState);
                    return;
                }

                player.Refire++;
                FireWeapon(player);
            }
            else
            {
                player.Refire = 0;
                CheckAmmo(player);
            }
        }


        private void BulletSlope(Mobj mo)
        {
            var hs = world.Hitscan;

            // See which target is to be aimed at.
            var angle = mo.Angle;

            currentBulletSlope = hs.AimLineAttack(mo, angle, Fixed.FromInt(1024));

            if (hs.LineTarget == null)
            {
                angle += new Angle(1 << 26);
                currentBulletSlope = hs.AimLineAttack(mo, angle, Fixed.FromInt(1024));
                if (hs.LineTarget == null)
                {
                    angle -= new Angle(2 << 26);
                    currentBulletSlope = hs.AimLineAttack(mo, angle, Fixed.FromInt(1024));
                }
            }
        }


        private void GunShot(Mobj mo, bool accurate)
        {
            var random = world.Random;

            var damage = 5 * (random.Next() % 3 + 1);

            var angle = mo.Angle;

            if (!accurate)
            {
                angle += new Angle((random.Next() - random.Next()) << 18);
            }

            world.Hitscan.LineAttack(mo, angle, MissileRange, currentBulletSlope, damage);
        }


        /// <summary>
        /// Spends <paramref name="count"/> of the current weapon's **own** ammo type.
        ///
        /// The stock fire actions spent <c>player.Ammo[(int)WeaponInfos[ReadyWeapon].Ammo]</c>,
        /// which is only valid for the nine stock weapons; a converted weapon's weapon number
        /// would read past that table. The type now comes from the WeaponTable, and a weapon
        /// with no ammo (or an ammo type absent from this load) spends nothing instead of
        /// crashing. The amounts are unchanged: each stock action spends what it always spent.
        /// </summary>
        private void SpendAmmo(Player player, int count)
        {
            var def = WeaponTable.Get((int)player.ReadyWeapon);
            var ammoIndex = def == null ? -1 : def.AmmoType;

            if (ammoIndex < 0 || ammoIndex >= player.Ammo.Length || count <= 0)
            {
                return;
            }

            player.Ammo[ammoIndex] -= count;
        }


        public void FirePistol(Player player)
        {
            world.StartSound(player.Mobj, Sfx.PISTOL, SfxType.Weapon);

            player.Mobj.SetState(MobjState.PlayAtk2);

            SpendAmmo(player, 1);

            var def = WeaponTable.Get((int)player.ReadyWeapon);
            world.PlayerBehavior.SetPlayerSprite(
                player,
                PlayerSprite.Flash,
                def != null ? def.FlashState : MobjState.Null);

            BulletSlope(player.Mobj);

            GunShot(player.Mobj, player.Refire == 0);
        }


        public void Light1(Player player)
        {
            player.ExtraLight = 1;
        }


        public void FireShotgun(Player player)
        {
            world.StartSound(player.Mobj, Sfx.SHOTGN, SfxType.Weapon);

            player.Mobj.SetState(MobjState.PlayAtk2);

            SpendAmmo(player, 1);

            var def = WeaponTable.Get((int)player.ReadyWeapon);
            world.PlayerBehavior.SetPlayerSprite(
                player,
                PlayerSprite.Flash,
                def != null ? def.FlashState : MobjState.Null);

            BulletSlope(player.Mobj);

            for (var i = 0; i < 7; i++)
            {
                GunShot(player.Mobj, false);
            }
        }


        public void Light2(Player player)
        {
            player.ExtraLight = 2;
        }


        public void FireCGun(Player player, PlayerSpriteDef psp)
        {
            world.StartSound(player.Mobj, Sfx.PISTOL, SfxType.Weapon);

            var def = WeaponTable.Get((int)player.ReadyWeapon);
            var ammoIndex = def == null ? -1 : def.AmmoType;

            if (ammoIndex >= 0 && ammoIndex < player.Ammo.Length && player.Ammo[ammoIndex] == 0)
            {
                return;
            }

            player.Mobj.SetState(MobjState.PlayAtk2);

            SpendAmmo(player, 1);

            // The chaingun's flash frames come one after another; the offset translates the
            // current fire frame into its matching flash frame.
            var flash = def != null ? def.FlashState : MobjState.Null;

            world.PlayerBehavior.SetPlayerSprite(
                player,
                PlayerSprite.Flash,
                (MobjState)((int)flash + psp.State.Number - DoomInfo.States[(int)MobjState.Chain1].Number));

            BulletSlope(player.Mobj);

            GunShot(player.Mobj, player.Refire == 0);
        }


        public void FireShotgun2(Player player)
        {
            world.StartSound(player.Mobj, Sfx.DSHTGN, SfxType.Weapon);

            player.Mobj.SetState(MobjState.PlayAtk2);

            SpendAmmo(player, 2);

            var def = WeaponTable.Get((int)player.ReadyWeapon);
            world.PlayerBehavior.SetPlayerSprite(
                player,
                PlayerSprite.Flash,
                def != null ? def.FlashState : MobjState.Null);

            BulletSlope(player.Mobj);

            var random = world.Random;
            var hs = world.Hitscan;

            for (var i = 0; i < 20; i++)
            {
                var damage = 5 * (random.Next() % 3 + 1);
                var angle = player.Mobj.Angle;
                angle += new Angle((random.Next() - random.Next()) << 19);
                hs.LineAttack(
                    player.Mobj,
                    angle,
                    MissileRange,
                    currentBulletSlope + new Fixed((random.Next() - random.Next()) << 5),
                    damage);
            }
        }


        public void CheckReload(Player player)
        {
            CheckAmmo(player);
        }


        public void OpenShotgun2(Player player)
        {
            world.StartSound(player.Mobj, Sfx.DBOPN, SfxType.Weapon);
        }


        public void LoadShotgun2(Player player)
        {
            world.StartSound(player.Mobj, Sfx.DBLOAD, SfxType.Weapon);
        }


        public void CloseShotgun2(Player player)
        {
            world.StartSound(player.Mobj, Sfx.DBCLS, SfxType.Weapon);
            ReFire(player);
        }


        public void GunFlash(Player player)
        {
            GunFlash(player, null, MobjState.Null);
        }


        /// <summary>
        /// A_GunFlash: start the flash sprite. A mod names its own flash state; the vanilla
        /// path (MobjState.Null) uses the current weapon's flash.
        /// </summary>
        public void GunFlash(Player player, PlayerSpriteDef psp, MobjState labelState)
        {
            player.Mobj.SetState(MobjState.PlayAtk2);

            var flash = labelState != MobjState.Null
                ? labelState
                : (WeaponTable.Get((int)player.ReadyWeapon)?.FlashState ?? MobjState.Null);

            world.PlayerBehavior.SetPlayerSprite(player, PlayerSprite.Flash, flash);
        }


        /// <summary>
        /// A_SelectWeapon: queue the weapon with the given DECORATE class name. A missing or
        /// empty name is a no-op, because the reflection table hands actions a player sprite,
        /// not a name; the movement is done by SetPlayerStateAction closing over the name.
        /// </summary>
        public void SelectWeapon(Player player, string name)
        {
            int index;

            if (!string.IsNullOrEmpty(name) && WeaponTable.TryGetIndex(name, out index))
            {
                player.PendingWeapon = (WeaponType)index;
            }
        }


        public void FireMissile(Player player)
        {
            SpendAmmo(player, 1);

            world.ThingAllocation.SpawnPlayerMissile(player.Mobj, MobjType.Rocket);
        }


        public void FirePlasma(Player player)
        {
            SpendAmmo(player, 1);

            var def = WeaponTable.Get((int)player.ReadyWeapon);
            var flash = def != null ? def.FlashState : MobjState.Null;

            world.PlayerBehavior.SetPlayerSprite(
                player,
                PlayerSprite.Flash,
                (MobjState)((int)flash + (world.Random.Next() & 1)));

            world.ThingAllocation.SpawnPlayerMissile(player.Mobj, MobjType.Plasma);
        }


        public void A_BFGsound(Player player)
        {
            world.StartSound(player.Mobj, Sfx.BFG, SfxType.Weapon);
        }


        public void FireBFG(Player player)
        {
            SpendAmmo(player, DoomInfo.DeHackEdConst.BfgCellsPerShot);

            world.ThingAllocation.SpawnPlayerMissile(player.Mobj, MobjType.Bfg);
        }


        public void BFGSpray(Mobj bfgBall)
        {
            var hs = world.Hitscan;
            var random = world.Random;

            // Offset angles from its attack angle.
            for (var i = 0; i < 40; i++)
            {
                var an = bfgBall.Angle - Angle.Ang90 / 2 + Angle.Ang90 / 40 * (uint)i;

                // bfgBall.Target is the originator (player) of the missile.
                hs.AimLineAttack(bfgBall.Target, an, Fixed.FromInt(16 * 64));

                if (hs.LineTarget == null)
                {
                    continue;
                }

                world.ThingAllocation.SpawnMobj(
                    hs.LineTarget.X,
                    hs.LineTarget.Y,
                    hs.LineTarget.Z + (hs.LineTarget.Height >> 2),
                    MobjType.Extrabfg);

                var damage = 0;
                for (var j = 0; j < 15; j++)
                {
                    damage += (random.Next() & 7) + 1;
                }

                world.ThingInteraction.DamageMobj(
                    hs.LineTarget,
                    bfgBall.Target,
                    bfgBall.Target,
                    damage);
            }
        }
    }
}
