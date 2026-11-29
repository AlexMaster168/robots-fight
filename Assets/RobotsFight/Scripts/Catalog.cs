using UnityEngine;

namespace RobotsFight
{
    public enum AbilityType { Dash, Shield, Repair, JumpJet, Overdrive, Emp, Blink, Turret }
    public enum Chassis { Biped, Spider, Tracks, Hover }
    public enum GunModel { Autocannon, Plasma, Rockets, Cannon, Rail, Grenade, Sword, Howitzer, Minigun, Laser, Flamer, Tesla, Mortar, Homing, Turret }

    public class WeaponDef
    {
        public string Name;
        public GunModel Model;
        public float Damage, FireRate, Speed, Spread, Range, Splash;
        public float Gravity, Fuse; // для навесных снарядов (гранаты, миномёт)
        public float Homing;        // град/с — доворот самонаводящихся ракет
        public int Chain;           // сколько раз молния перескакивает на соседних врагов
        public float ChainRange;
        public float Size = 0.25f;
        public int Pellets = 1;
        public Color Color;
    }

    public class RobotDef
    {
        public string Name, Role, Description;
        public float Hp, Speed, Scale = 1f;
        public Chassis Chassis;
        public WeaponDef[] Weapons;
        public AbilityType Ability;
        public float AbilityCooldown;

        public string AbilityName => Ability switch
        {
            AbilityType.Dash => "Рывок",
            AbilityType.Shield => "Энергощит",
            AbilityType.Repair => "Ремкомплект",
            AbilityType.JumpJet => "Прыжковый ранец",
            AbilityType.Overdrive => "Форсаж",
            AbilityType.Emp => "ЭМИ-удар",
            AbilityType.Blink => "Телепорт",
            AbilityType.Turret => "Турель",
            _ => "?"
        };

        public float MaxRange
        {
            get
            {
                float r = 0;
                foreach (var w in Weapons) r = Mathf.Max(r, w.Range);
                return r;
            }
        }

        /// <summary>Дистанция, на которой боту комфортно воевать.</summary>
        public float PreferredRange
        {
            get
            {
                float r = float.MaxValue;
                foreach (var w in Weapons) r = Mathf.Min(r, w.Range);
                return Mathf.Clamp(r * 0.6f, 18f, 90f);
            }
        }
    }

    public static class Catalog
    {
        public static readonly WeaponDef Autocannon = new()
        {
            Name = "Автопушка", Model = GunModel.Autocannon, Damage = 28, FireRate = 8,
            Speed = 130, Spread = 1.4f, Range = 160, Size = 0.2f, Color = new Color(1f, 0.85f, 0.3f),
        };

        public static readonly WeaponDef Plasma = new()
        {
            Name = "Плазмомёт", Model = GunModel.Plasma, Damage = 22, Pellets = 8, FireRate = 1.3f,
            Speed = 90, Spread = 5f, Range = 60, Size = 0.3f, Color = new Color(0.3f, 0.95f, 1f),
        };

        public static readonly WeaponDef Rockets = new()
        {
            Name = "Ракеты", Model = GunModel.Rockets, Damage = 160, Splash = 4.5f, FireRate = 2.2f,
            Speed = 55, Spread = 1.5f, Range = 220, Size = 0.35f, Color = new Color(1f, 0.5f, 0.15f),
        };

        public static readonly WeaponDef Cannon = new()
        {
            Name = "Тяжёлое орудие", Model = GunModel.Cannon, Damage = 230, Splash = 2.5f, FireRate = 0.9f,
            Speed = 150, Spread = 0.4f, Range = 250, Size = 0.4f, Color = new Color(1f, 0.95f, 0.7f),
        };

        public static readonly WeaponDef Railgun = new()
        {
            Name = "Рельсотрон", Model = GunModel.Rail, Damage = 650, FireRate = 0.45f,
            Speed = 450, Spread = 0f, Range = 450, Size = 0.25f, Color = new Color(0.75f, 0.4f, 1f),
        };

        public static readonly WeaponDef Minigun = new()
        {
            Name = "Миниган", Model = GunModel.Minigun, Damage = 12, FireRate = 16,
            Speed = 140, Spread = 2.6f, Range = 130, Size = 0.16f, Color = new Color(1f, 0.72f, 0.25f),
        };

        public static readonly WeaponDef Laser = new()
        {
            Name = "Лазер", Model = GunModel.Laser, Damage = 30, FireRate = 7,
            Speed = 700, Spread = 0.15f, Range = 210, Size = 0.12f, Color = new Color(1f, 0.2f, 0.28f),
        };

        public static readonly WeaponDef Flamer = new()
        {
            Name = "Огнемёт", Model = GunModel.Flamer, Damage = 6, Pellets = 3, FireRate = 10,
            Speed = 34, Spread = 7f, Range = 30, Size = 0.6f, Color = new Color(1f, 0.5f, 0.1f),
        };

        /// <summary>Молния: прямое попадание + до 3 перескоков на врагов в 14 м (каждый слабее).</summary>
        public static readonly WeaponDef Tesla = new()
        {
            Name = "Тесла", Model = GunModel.Tesla, Damage = 140, FireRate = 1.4f, Chain = 3, ChainRange = 14f,
            Speed = 260, Spread = 0f, Range = 75, Size = 0.32f, Color = new Color(0.55f, 0.78f, 1f),
        };

        /// <summary>Навесной огонь через укрытия. Speed — условная «скорость» для расчёта времени полёта.</summary>
        public static readonly WeaponDef Mortar = new()
        {
            Name = "Миномёт", Model = GunModel.Mortar, Damage = 280, Splash = 6f, Gravity = 25f, FireRate = 0.6f,
            Speed = 40, Spread = 1.5f, Range = 180, Size = 0.5f, Color = new Color(0.95f, 0.9f, 0.35f),
        };

        public static readonly WeaponDef Homing = new()
        {
            Name = "Умные ракеты", Model = GunModel.Homing, Damage = 95, Splash = 3f, FireRate = 1.6f, Homing = 110f,
            Speed = 42, Spread = 6f, Range = 240, Size = 0.3f, Color = new Color(1f, 0.35f, 0.65f),
        };

        public static readonly WeaponDef TurretGun = new()
        {
            Name = "Турель", Model = GunModel.Turret, Damage = 20, FireRate = 6,
            Speed = 150, Spread = 1.5f, Range = 90, Size = 0.18f, Color = new Color(0.6f, 1f, 0.5f),
        };

        public static readonly WeaponDef Emp = new() { Name = "ЭМИ", Color = new Color(0.45f, 0.7f, 1f) };
        public const float EmpRadius = 18f, EmpDamage = 180f, EmpStun = 3f;

        public static readonly WeaponDef Grenade = new()
        {
            Name = "Граната", Model = GunModel.Grenade, Damage = 500, Splash = 7f, Gravity = 25f, Fuse = 3f,
            Range = 9999, Size = 0.55f, Color = new Color(0.45f, 1f, 0.3f),
        };

        public static readonly WeaponDef Sword = new()
        {
            Name = "Меч", Model = GunModel.Sword, Damage = 450, Color = new Color(0.4f, 0.95f, 1f),
        };

        public const int GrenadesPerDrop = 99;

        /// <summary>Гаубица на спине: навесной снаряд по кнопке, огромный взрыв, долгая перезарядка.</summary>
        public static readonly WeaponDef Howitzer = new()
        {
            Name = "Гаубица", Model = GunModel.Howitzer, Damage = 1500, Splash = 12f, Gravity = 25f,
            Range = 9999, Size = 0.9f, Color = new Color(1f, 0.65f, 0.25f),
        };
        public const float HowitzerCooldown = 15f, HowitzerMaxRange = 260f;

        public static readonly WeaponDef Lava = new() { Name = "Лава", Color = new Color(1f, 0.45f, 0.1f) };
        public static readonly WeaponDef Acid = new() { Name = "Кислота", Color = new Color(0.5f, 1f, 0.2f) };

        public static readonly RobotDef[] Robots =
        {
            new()
            {
                Name = "Стриж", Role = "Разведчик", Description = "Быстрый и хрупкий. Врывается, стреляет, уходит рывком.",
                Hp = 1400, Speed = 10f, Scale = 0.85f, Chassis = Chassis.Biped,
                Weapons = new[] { Autocannon, Autocannon }, Ability = AbilityType.Dash, AbilityCooldown = 6f,
            },
            new()
            {
                Name = "Гризли", Role = "Штурмовик", Description = "Паук ближнего боя: два плазмомёта, ракеты и щит.",
                Hp = 2600, Speed = 7f, Scale = 1.05f, Chassis = Chassis.Spider,
                Weapons = new[] { Plasma, Plasma, Rockets }, Ability = AbilityType.Shield, AbilityCooldown = 14f,
            },
            new()
            {
                Name = "Титан", Role = "Танк", Description = "Гусеничная крепость. Медленный, толстый, чинится на ходу.",
                Hp = 4200, Speed = 4.5f, Scale = 1.3f, Chassis = Chassis.Tracks,
                Weapons = new[] { Cannon, Cannon, Rockets }, Ability = AbilityType.Repair, AbilityCooldown = 18f,
            },
            new()
            {
                Name = "Сокол", Role = "Снайпер", Description = "Рельсотрон на дальней, автопушка вблизи, ранец для позиций.",
                Hp = 1700, Speed = 7.5f, Scale = 0.95f, Chassis = Chassis.Biped,
                Weapons = new[] { Railgun, Autocannon }, Ability = AbilityType.JumpJet, AbilityCooldown = 8f,
            },
            new()
            {
                Name = "Шершень", Role = "Рейдер", Description = "Два минигана и форсаж: 5 с стреляет почти вдвое чаще и бегает быстрее.",
                Hp = 2000, Speed = 8.5f, Scale = 0.95f, Chassis = Chassis.Biped,
                Weapons = new[] { Minigun, Minigun }, Ability = AbilityType.Overdrive, AbilityCooldown = 15f,
            },
            new()
            {
                Name = "Феникс", Role = "Поджигатель", Description = "Парит над землёй (лава не жжёт), огнемёты вплотную, телепорт в гущу боя.",
                Hp = 2200, Speed = 8f, Scale = 1f, Chassis = Chassis.Hover,
                Weapons = new[] { Flamer, Flamer, Homing }, Ability = AbilityType.Blink, AbilityCooldown = 7f,
            },
            new()
            {
                Name = "Гроза", Role = "Контроль", Description = "Молнии скачут между врагами, ЭМИ бьёт всех рядом и глушит им оружие.",
                Hp = 2500, Speed = 6.5f, Scale = 1.1f, Chassis = Chassis.Spider,
                Weapons = new[] { Tesla, Tesla, Laser }, Ability = AbilityType.Emp, AbilityCooldown = 16f,
            },
            new()
            {
                Name = "Бастион", Role = "Артиллерия", Description = "Миномёты бьют навесом через укрытия, лазер добивает, турель держит фланг.",
                Hp = 3400, Speed = 5f, Scale = 1.2f, Chassis = Chassis.Tracks,
                Weapons = new[] { Mortar, Mortar, Laser }, Ability = AbilityType.Turret, AbilityCooldown = 20f,
            },
        };

        public static RobotDef RandomRobot() => Robots[Random.Range(0, Robots.Length)];
    }
}
