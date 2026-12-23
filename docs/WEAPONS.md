# DECORATE-оружие

Как устроена поддержка оружия из DECORATE и что уже работает, а что честно названо неработающим.

## Модель

Движок хранит оружие в фиксированном перечислении `WeaponType` (девять стоковых) и в
`DoomInfo.WeaponInfos`. Оружие мода добавляется **в хвост** этой же таблицы — тем же приёмом, что
и спрайты (`SpriteTable`):

- `WeaponTable` (`src/Doom/World/WeaponTable.cs`) — список `WeaponDef`. Первые девять записей —
  стоковые (из `DoomInfo.WeaponInfos`), дальше — то, что принёс мод. Стоковый порядок не меняется
  никогда: сохранение, сетевая команда и бот хранят номер оружия, и номер обязан значить одно и
  то же.
- `AmmoTable` (`src/Doom/World/AmmoTable.cs`) — то же для боеприпасов: четыре стоковых
  (`Clip`, `Shell`, `Cell`, `RocketAmmo`) и дальше свои (`kgClip`, `kgShell`…).
- `WeaponDef` — состояния (`Ready`, `Select`, `Deselect`, `Fire`, `Flash`, `AltFire`, `AltFlash`,
  `Raise`, `Lower`) как обычные номера состояний, плюс `AmmoType`, `AmmoUse`, `AmmoGive`,
  `Slot`, `SelectionOrder`. `MobjState.Null` значит «такого состояния у оружия нет»: у стокового
  пистолета нет отдельных `Select`/`Deselect`, и это не ошибка.

Состояния оружия конвертируются тем же читателем кадров, что и у монстров, и рисуются тем же
рендерером спрайтов: `WeaponBehavior` больше не знает, что это стоковый пистолет, ему нужен номер
состояния.

## Порядок загрузки

Таблицы сбрасываются в сток **в начале загрузки** и заполняются до того, как скрипты начнут
конвертироваться: конвертер называет оружие и состояния по именам, и таблица, заполненная позже,
для него не существует. Ровно та же ошибка уже была со спрайтами — 683 кадра `ademo1.wad`.

## Что должен делать конвертер (DECORATE → SharpScript)

Актор с родителем `DoomWeapon`, `Weapon` или стоковым оружием (`Pistol`, `Shotgun`, `Chaingun`,
`RocketLauncher`, `PlasmaRifle`, `BFG9000`, `Chainsaw`, `SuperShotgun`, `Fist`) считается
оружием. Актор с родителем `Ammo` — боеприпасом.

Свойства оружия: `Weapon.AmmoType`, `Weapon.AmmoUse`, `Weapon.AmmoGive`, `Weapon.AmmoType1`,
`Weapon.AmmoType2`, `Weapon.AmmoUse1`, `Weapon.AmmoUse2`, `Weapon.AmmoGive1`, `Weapon.AmmoGive2`,
`Weapon.SlotNumber`, `Weapon.SelectionOrder`. Свойства боеприпаса: `Inventory.MaxAmount`,
`Inventory.Amount`. Всё, что не перенесено, называется в отчёте — правило общее для DECORATE.

Состояния оружия: метки `Ready`, `Select`, `Deselect`, `Fire`, `AltFire`, `Flash`, `AltFlash`,
`Raise`, `Lower`. Остальные метки — обычные метки актора.

## Что делает движок

- выбор оружия по слоту и `SelectionOrder`;
- подъём/опускание (`A_Raise`, `A_Lower`), готовность (`A_WeaponReady`), повтор (`A_ReFire`),
  вспышка (`A_GunFlash`), свет (`A_Light0`, `A_Light1`, `A_Light2`), выбор (`A_SelectWeapon`);
- расход боеприпаса своего типа, а не стокового.

## Чего пока нет

Пишется по мере реализации. Ниже — то, что намеренно не обещается, пока не сделано:

- альтернативный огонь (`AltFire`, `AltFlash`) — разбирается, но не исполняется, пока не
  подключён;
- двойное оружие (`A_JumpIfInventory` в `Ready` работает как обычное действие, но
  «два пистолета» — это логика мода, а не движка);
- звуки оружия по имени (`AttackSound`/`SeeSound` через SNDINFO) — только то, что умеет
  `A_StartSound`.
