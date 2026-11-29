using System.Collections.Generic;
using UnityEngine;

namespace RobotsFight
{
    /// <summary>Тело робота: движение, торс/оружие, способность, здоровье. Решения принимает Brain.</summary>
    public class Robot : MonoBehaviour
    {
        public RobotDef Def { get; private set; }
        public Pilot Pilot { get; private set; }
        public int Team => Pilot.Team;
        public float Hp { get; private set; }
        public float MaxHp { get; private set; }
        public bool Alive { get; private set; } = true;
        public CharacterController Cc { get; private set; }
        public readonly List<Weapon> Weapons = new();
        public Brain Brain;

        // Входы, которые выставляет мозг
        [System.NonSerialized] public Vector3 MoveInput;
        [System.NonSerialized] public float HullYaw;
        [System.NonSerialized] public Vector3 AimPoint;
        [System.NonSerialized] public bool FireInput;
        [System.NonSerialized] public bool Interact;
        [System.NonSerialized] public bool SprintInput;
        [System.NonSerialized] public bool FlyInput;

        // Бег и прыжок
        public const float SprintMultiplier = 1.6f, SprintDuration = 4f, StaminaRegenTime = 3f, JumpSpeed = 9f;
        public float Stamina { get; private set; } = 1f;
        public bool Sprinting { get; private set; }
        float staminaRegenAt;

        // Перепрыгивание препятствий и полёт на ранце
        public const float MaxVaultHeight = 7f, FlightDuration = 5f, FuelRegenTime = 4f, FlyClimbSpeed = 8f;
        public float Fuel { get; private set; } = 1f;
        public bool Flying { get; private set; }
        float airTime, fuelRegenAt;
        float Gravity => 25f * World.GravityMult;

        // Гаубица на спине
        public float HowitzerReadyIn => Mathf.Max(0, howitzerReadyAt - Time.time);
        float howitzerReadyAt, howitzerKickAt = -99f;
        Transform howitzerPivot, howitzerMuzzle;
        Vector3 howitzerBase;

        // Аптечка и щит — у всех, в любой момент боя, с коротким откатом
        public const float MedkitCooldown = 8f, MedkitHeal = 0.4f, MedkitTime = 1f;
        public const float ShieldItemCooldown = 10f, ShieldItemTime = 4f;
        public float MedkitReadyIn => Mathf.Max(0, medkitReadyAt - Time.time);
        public float ShieldItemReadyIn => Mathf.Max(0, shieldItemReadyAt - Time.time);
        public bool Healing => Time.time < medkitUntil;
        float medkitReadyAt, shieldItemReadyAt, medkitUntil;

        // Новые способности: форсаж, ЭМИ (оглушение), телепорт, турель
        public const float OverdriveTime = 5f, OverdriveFireMult = 1.8f, OverdriveSpeedMult = 1.3f, BlinkDistance = 24f;
        public bool Overdrive => Time.time < overdriveUntil;
        public bool Stunned => Time.time < stunnedUntil;
        public bool Hovering => Def.Chassis == Chassis.Hover;
        float overdriveUntil, stunnedUntil;
        Transform overdriveFx, stunFx, hoverFx;

        // Счётчики для автотеста
        public static int VaultCount, FlightCount, HowitzerCount, MedkitCount, ShieldItemCount, AbilityCount;

        public Vector3 Velocity { get; private set; }
        public float Height => Cc.height;
        public Vector3 Center => transform.position + Vector3.up * (Cc.height * 0.5f);
        public Vector3 Top => transform.position + Vector3.up * (Cc.height + 0.4f);
        public Vector3 Eye => torso.position + Vector3.up * (0.6f * Def.Scale);
        public float LastDamagedTime { get; private set; } = -99f;
        public float LastFireTime { get; private set; } = -99f;
        public bool ShieldActive => Time.time < shieldUntil;
        public bool Repairing => Time.time < repairUntil;
        public bool Invulnerable => Time.time < invulnUntil;
        public float AbilityReadyIn => Mathf.Max(0, abilityReadyAt - Time.time);
        public float AbilityCharge => 1f - AbilityReadyIn / Def.AbilityCooldown;

        float TurnSpeed => 140f / Def.Scale;
        float TorsoTurnSpeed => 220f / Def.Scale;

        // Инвентарь: меч и гранаты
        public const float MeleeCooldown = 1.4f, GrenadeCooldown = 1f, SwingTime = 0.3f;
        public int Grenades { get; private set; } = Catalog.GrenadesPerDrop;
        public float MeleeReach => 4.2f * Def.Scale;
        public float MeleeReadyIn => Mathf.Max(0, meleeReadyAt - Time.time);
        public float GrenadeReadyIn => Mathf.Max(0, grenadeReadyAt - Time.time);
        float meleeReadyAt, grenadeReadyAt, swingStart = -99f;
        bool meleeHitDone = true;
        Transform swordPivot;
        static readonly Quaternion SwordSheathed = Quaternion.Euler(-115, 0, -25);

        Transform torso, shieldFx, repairFx, jetFx;
        readonly List<Transform> gunPivots = new();
        readonly List<Transform> legs = new();
        readonly List<float> legBaseYaw = new();
        float torsoYaw, velY, walkPhase, abilityReadyAt, shieldUntil, repairUntil, dashUntil, invulnUntil;
        Vector3 dashVel;
        Pilot lastAttacker;
        WeaponDef lastWeapon;

        public static Robot Create(Pilot pilot, RobotDef def, Vector3 pos, Quaternion rot, Transform parent)
        {
            var go = new GameObject($"Robot_{pilot.Name}");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, rot);
            var r = go.AddComponent<Robot>();
            r.Init(pilot, def);
            return r;
        }

        void Init(Pilot pilot, RobotDef def)
        {
            Pilot = pilot;
            Def = def;
            MaxHp = Hp = def.Hp * pilot.HpMult;
            float hipY = BuildVisual();

            float s = def.Scale;
            Cc = gameObject.AddComponent<CharacterController>();
            Cc.height = hipY + 1.15f * s;
            Cc.radius = (def.Chassis == Chassis.Tracks || def.Chassis == Chassis.Hover ? 1.1f : 0.95f) * s;
            Cc.center = Vector3.up * (Cc.height * 0.5f);
            Cc.stepOffset = 0.5f;
            Cc.slopeLimit = 50f;
            Cc.skinWidth = 0.08f;

            torsoYaw = HullYaw = transform.eulerAngles.y;
            AimPoint = transform.position + transform.forward * 60f + Vector3.up * Cc.height;
            invulnUntil = Time.time + 2.5f;
            abilityReadyAt = Time.time + 2f;
        }

        // ---------------------------------------------------------------- Визуал из примитивов
        float BuildVisual()
        {
            float s = Def.Scale;
            var dark = new Color(0.16f, 0.17f, 0.19f);
            var metal = new Color(0.42f, 0.44f, 0.47f);
            var team = Pilot.Color;
            var body = Color.Lerp(team, metal, 0.35f);
            var root = transform;
            float hipY;

            switch (Def.Chassis)
            {
                case Chassis.Spider:
                    hipY = 1.1f * s;
                    for (int i = 0; i < 4; i++)
                    {
                        float yaw = 45f + 90f * i;
                        var pivot = Shapes.Node("Leg", root, new Vector3(0, hipY, 0));
                        pivot.localRotation = Quaternion.Euler(0, yaw, 0);
                        Shapes.Prim(PrimitiveType.Cube, pivot, new Vector3(0, 0.1f * s, 0.7f * s), new Vector3(0.3f, 0.3f, 1.3f) * s, metal);
                        Shapes.Prim(PrimitiveType.Cube, pivot, new Vector3(0, -0.45f * s, 1.35f * s), new Vector3(0.28f, 1.3f, 0.28f) * s, dark);
                        legs.Add(pivot);
                        legBaseYaw.Add(yaw);
                    }
                    Shapes.Prim(PrimitiveType.Cube, root, new Vector3(0, hipY, 0), new Vector3(1.2f, 0.45f, 1.2f) * s, dark);
                    break;

                case Chassis.Tracks:
                    hipY = 1.0f * s;
                    for (int i = -1; i <= 1; i += 2)
                    {
                        Shapes.Prim(PrimitiveType.Cube, root, new Vector3(0.78f * i * s, 0.4f * s, 0), new Vector3(0.55f, 0.8f, 2.3f) * s, dark);
                        for (int w = -1; w <= 1; w++)
                        {
                            var wheel = Shapes.Prim(PrimitiveType.Cylinder, root, new Vector3(0.8f * i * s, 0.4f * s, 0.75f * w * s),
                                new Vector3(0.6f, 0.3f, 0.6f) * s, metal);
                            wheel.localRotation = Quaternion.Euler(0, 0, 90);
                        }
                    }
                    Shapes.Prim(PrimitiveType.Cube, root, new Vector3(0, 0.75f * s, 0), new Vector3(1.1f, 0.5f, 1.9f) * s, metal);
                    break;

                case Chassis.Hover:
                    // Парящая платформа: диск, сопла по бокам и светящееся кольцо антиграва снизу
                    hipY = 1.25f * s;
                    Shapes.Prim(PrimitiveType.Cylinder, root, new Vector3(0, 0.95f * s, 0), new Vector3(1.9f, 0.18f, 1.9f) * s, dark);
                    Shapes.Prim(PrimitiveType.Cylinder, root, new Vector3(0, 0.75f * s, 0), new Vector3(1.4f, 0.12f, 1.4f) * s, metal);
                    hoverFx = Shapes.Prim(PrimitiveType.Cylinder, root, new Vector3(0, 0.55f * s, 0), new Vector3(1.2f, 0.04f, 1.2f) * s,
                        new Color(1f, 0.55f, 0.15f), glow: true);
                    for (int i = -1; i <= 1; i += 2)
                    {
                        var pod = Shapes.Prim(PrimitiveType.Cylinder, root, new Vector3(1.05f * i * s, 0.9f * s, 0), new Vector3(0.45f, 0.5f, 0.45f) * s, metal);
                        pod.localRotation = Quaternion.Euler(90, 0, 0);
                        Shapes.Prim(PrimitiveType.Cube, root, new Vector3(1.05f * i * s, 0.9f * s, -0.52f * s), new Vector3(0.3f, 0.3f, 0.05f) * s,
                            new Color(1f, 0.55f, 0.15f), glow: true);
                    }
                    Shapes.Prim(PrimitiveType.Cube, root, new Vector3(0, hipY, 0), new Vector3(1.0f, 0.35f, 0.9f) * s, dark);
                    break;

                default: // Biped
                    hipY = 1.3f * s;
                    for (int i = -1; i <= 1; i += 2)
                    {
                        var pivot = Shapes.Node("Leg", root, new Vector3(0.45f * i * s, hipY, 0));
                        Shapes.Prim(PrimitiveType.Cube, pivot, new Vector3(0, -0.35f * s, 0), new Vector3(0.38f, 0.75f, 0.45f) * s, metal);
                        Shapes.Prim(PrimitiveType.Cube, pivot, new Vector3(0, -0.95f * s, 0.05f * s), new Vector3(0.32f, 0.6f, 0.38f) * s, dark);
                        Shapes.Prim(PrimitiveType.Cube, pivot, new Vector3(0, -1.24f * s, 0.12f * s), new Vector3(0.45f, 0.12f, 0.75f) * s, dark);
                        legs.Add(pivot);
                        legBaseYaw.Add(0);
                    }
                    Shapes.Prim(PrimitiveType.Cube, root, new Vector3(0, hipY, 0), new Vector3(1.15f, 0.35f, 0.7f) * s, dark);
                    break;
            }

            torso = Shapes.Node("Torso", root, new Vector3(0, hipY + 0.2f * s, 0));
            Shapes.Prim(PrimitiveType.Cube, torso, new Vector3(0, 0.4f * s, -0.05f * s), new Vector3(1.3f, 0.85f, 1.05f) * s, body);
            Shapes.Prim(PrimitiveType.Cube, torso, new Vector3(0, 0.5f * s, 0.5f * s), new Vector3(0.7f, 0.3f, 0.15f) * s, new Color(0.2f, 0.95f, 1f), glow: true);
            Shapes.Prim(PrimitiveType.Cube, torso, new Vector3(0, 0.86f * s, -0.1f * s), new Vector3(1.0f, 0.1f, 0.8f) * s, team, glow: true);
            Shapes.Prim(PrimitiveType.Cube, torso, new Vector3(0, 0.35f * s, -0.7f * s), new Vector3(0.9f, 0.6f, 0.35f) * s, dark);

            for (int i = 0; i < Def.Weapons.Length; i++)
            {
                Vector3 mount = i switch
                {
                    0 => new Vector3(-0.95f, 0.45f, 0.05f),
                    1 => new Vector3(0.95f, 0.45f, 0.05f),
                    _ => new Vector3(i == 2 ? 0.45f : -0.45f, 1.1f, -0.2f),
                } * s;
                var pivot = Shapes.Node("Gun", torso, mount);
                var muzzle = BuildGun(pivot, Def.Weapons[i], s, dark, metal);
                gunPivots.Add(pivot);
                Weapons.Add(new Weapon(Def.Weapons[i], muzzle) { Spinner = pivot.Find("Spin") });
            }

            // Меч за спиной
            swordPivot = Shapes.Node("Sword", torso, new Vector3(0, 0.55f * s, -0.1f * s));
            Shapes.Prim(PrimitiveType.Cube, swordPivot, new Vector3(0, 0, 0.2f * s), new Vector3(0.14f, 0.14f, 0.45f) * s, dark);
            Shapes.Prim(PrimitiveType.Cube, swordPivot, new Vector3(0, 0, 0.45f * s), new Vector3(0.6f, 0.12f, 0.12f) * s, metal);
            Shapes.Prim(PrimitiveType.Cube, swordPivot, new Vector3(0, 0, 1.75f * s), new Vector3(0.08f, 0.3f, 2.5f) * s, Catalog.Sword.Color, glow: true);
            swordPivot.localRotation = SwordSheathed;

            // Гаубица за левым плечом, ствол задран вверх-вперёд
            howitzerBase = new Vector3(-0.55f * s, 0.75f * s, -0.75f * s);
            howitzerPivot = Shapes.Node("Howitzer", torso, howitzerBase);
            howitzerPivot.localRotation = Quaternion.Euler(-55, 0, 0);
            Shapes.Prim(PrimitiveType.Cube, howitzerPivot, new Vector3(0, 0, 0.1f * s), new Vector3(0.55f, 0.55f, 0.7f) * s, dark);
            Barrel(howitzerPivot, 0.42f * s, 1.3f * s, 0.4f * s, metal);
            Shapes.Prim(PrimitiveType.Cylinder, howitzerPivot, new Vector3(0, 0, 1.72f * s), new Vector3(0.5f, 0.05f, 0.5f) * s, Catalog.Howitzer.Color, glow: true)
                .localRotation = Quaternion.Euler(90, 0, 0);
            howitzerMuzzle = Shapes.Node("HowitzerMuzzle", howitzerPivot, new Vector3(0, 0, 1.9f * s));

            // Эффекты способностей
            shieldFx = Shapes.Node("Shield", torso, new Vector3(0, 0.3f * s, 1.6f * s));
            var sc = new Color(0.3f, 0.8f, 1f);
            Shapes.Prim(PrimitiveType.Cube, shieldFx, Vector3.zero, new Vector3(2.4f, 2.4f, 0.08f) * s, sc, glow: true);
            Shapes.Prim(PrimitiveType.Cube, shieldFx, new Vector3(-1.35f * s, 0, -0.4f * s), new Vector3(0.08f, 2.4f, 0.9f) * s, sc, glow: true);
            Shapes.Prim(PrimitiveType.Cube, shieldFx, new Vector3(1.35f * s, 0, -0.4f * s), new Vector3(0.08f, 2.4f, 0.9f) * s, sc, glow: true);
            shieldFx.gameObject.SetActive(false);

            repairFx = Shapes.Prim(PrimitiveType.Sphere, root, new Vector3(0, hipY + 1.8f * s, 0), Vector3.one * 0.5f * s, new Color(0.3f, 1f, 0.4f), glow: true);
            repairFx.gameObject.SetActive(false);

            jetFx = Shapes.Node("Jets", root, new Vector3(0, hipY * 0.6f, -0.6f * s));
            for (int i = -1; i <= 1; i += 2)
                Shapes.Prim(PrimitiveType.Sphere, jetFx, new Vector3(0.35f * i * s, 0, 0), new Vector3(0.35f, 0.7f, 0.35f) * s, new Color(1f, 0.55f, 0.1f), glow: true);
            jetFx.gameObject.SetActive(false);

            overdriveFx = Shapes.Node("Overdrive", torso, Vector3.zero);
            for (int i = -1; i <= 1; i += 2)
                Shapes.Prim(PrimitiveType.Cube, overdriveFx, new Vector3(0.7f * i * s, 0.4f * s, -0.05f * s), new Vector3(0.06f, 0.9f, 1.1f) * s,
                    new Color(1f, 0.3f, 0.1f), glow: true);
            overdriveFx.gameObject.SetActive(false);

            stunFx = Shapes.Prim(PrimitiveType.Sphere, torso, new Vector3(0, 1.3f * s, 0), new Vector3(1.6f, 0.15f, 1.6f) * s, Catalog.Emp.Color, glow: true);
            stunFx.gameObject.SetActive(false);

            return hipY;
        }

        static Transform BuildGun(Transform pivot, WeaponDef w, float s, Color dark, Color metal)
        {
            float len;
            switch (w.Model)
            {
                case GunModel.Plasma:
                    Shapes.Prim(PrimitiveType.Cube, pivot, new Vector3(0, 0, 0.2f * s), new Vector3(0.45f, 0.45f, 0.75f) * s, metal);
                    Barrel(pivot, 0.34f * s, 0.55f * s, 0.55f * s, dark);
                    Shapes.Prim(PrimitiveType.Cube, pivot, new Vector3(0, 0, 1.1f * s), new Vector3(0.28f, 0.28f, 0.05f) * s, w.Color, glow: true);
                    len = 1.15f;
                    break;
                case GunModel.Rockets:
                    Shapes.Prim(PrimitiveType.Cube, pivot, new Vector3(0, 0, 0.1f * s), new Vector3(0.65f, 0.5f, 0.85f) * s, dark);
                    for (int x = -1; x <= 1; x += 2)
                    for (int y = -1; y <= 1; y += 2)
                        Shapes.Prim(PrimitiveType.Cube, pivot, new Vector3(0.15f * x * s, 0.11f * y * s, 0.53f * s), new Vector3(0.16f, 0.14f, 0.02f) * s, w.Color, glow: true);
                    len = 0.6f;
                    break;
                case GunModel.Cannon:
                    Shapes.Prim(PrimitiveType.Cube, pivot, new Vector3(0, 0, 0.15f * s), new Vector3(0.55f, 0.55f, 0.95f) * s, metal);
                    Barrel(pivot, 0.26f * s, 1.7f * s, 0.55f * s, dark);
                    len = 2.25f;
                    break;
                case GunModel.Rail:
                    Shapes.Prim(PrimitiveType.Cube, pivot, new Vector3(0, 0, 0.1f * s), new Vector3(0.45f, 0.45f, 0.8f) * s, metal);
                    Shapes.Prim(PrimitiveType.Cube, pivot, new Vector3(-0.13f * s, 0, 1.3f * s), new Vector3(0.07f, 0.22f, 2.0f) * s, dark);
                    Shapes.Prim(PrimitiveType.Cube, pivot, new Vector3(0.13f * s, 0, 1.3f * s), new Vector3(0.07f, 0.22f, 2.0f) * s, dark);
                    Shapes.Prim(PrimitiveType.Cube, pivot, new Vector3(0, 0, 1.2f * s), new Vector3(0.06f, 0.06f, 1.8f) * s, w.Color, glow: true);
                    len = 2.3f;
                    break;
                case GunModel.Minigun:
                {
                    Shapes.Prim(PrimitiveType.Cube, pivot, new Vector3(0, 0, 0.1f * s), new Vector3(0.48f, 0.48f, 0.7f) * s, metal);
                    var spin = Shapes.Node("Spin", pivot, new Vector3(0, 0, 0.45f * s));
                    for (int k = 0; k < 6; k++)
                    {
                        float a = k * 60f * Mathf.Deg2Rad;
                        var b = Shapes.Prim(PrimitiveType.Cylinder, spin, new Vector3(Mathf.Cos(a) * 0.13f * s, Mathf.Sin(a) * 0.13f * s, 0.6f * s),
                            new Vector3(0.08f, 0.6f, 0.08f) * s, dark);
                        b.localRotation = Quaternion.Euler(90, 0, 0);
                    }
                    Shapes.Prim(PrimitiveType.Cylinder, spin, new Vector3(0, 0, 0.9f * s), new Vector3(0.38f, 0.04f, 0.38f) * s, metal)
                        .localRotation = Quaternion.Euler(90, 0, 0);
                    len = 1.7f;
                    break;
                }
                case GunModel.Laser:
                    Shapes.Prim(PrimitiveType.Cube, pivot, new Vector3(0, 0, 0.3f * s), new Vector3(0.32f, 0.4f, 1.1f) * s, metal);
                    Shapes.Prim(PrimitiveType.Cube, pivot, new Vector3(0, 0.12f * s, 0.3f * s), new Vector3(0.34f, 0.06f, 0.9f) * s, w.Color, glow: true);
                    Barrel(pivot, 0.12f * s, 0.6f * s, 0.85f * s, dark);
                    Shapes.Prim(PrimitiveType.Sphere, pivot, new Vector3(0, 0, 1.5f * s), Vector3.one * 0.16f * s, w.Color, glow: true);
                    len = 1.55f;
                    break;
                case GunModel.Flamer:
                    Shapes.Prim(PrimitiveType.Cylinder, pivot, new Vector3(0, -0.05f * s, 0.15f * s), new Vector3(0.5f, 0.35f, 0.5f) * s, new Color(0.6f, 0.2f, 0.1f))
                        .localRotation = Quaternion.Euler(90, 0, 0);
                    Barrel(pivot, 0.26f * s, 0.6f * s, 0.45f * s, dark);
                    Shapes.Prim(PrimitiveType.Cylinder, pivot, new Vector3(0, 0, 1.08f * s), new Vector3(0.34f, 0.05f, 0.34f) * s, w.Color, glow: true)
                        .localRotation = Quaternion.Euler(90, 0, 0);
                    len = 1.15f;
                    break;
                case GunModel.Tesla:
                    Shapes.Prim(PrimitiveType.Cube, pivot, new Vector3(0, 0, 0.15f * s), new Vector3(0.45f, 0.45f, 0.75f) * s, metal);
                    for (int k = -1; k <= 1; k += 2)
                        Shapes.Prim(PrimitiveType.Cube, pivot, new Vector3(0.14f * k * s, 0, 0.8f * s), new Vector3(0.06f, 0.06f, 0.7f) * s, dark);
                    Shapes.Prim(PrimitiveType.Sphere, pivot, new Vector3(0, 0, 0.75f * s), Vector3.one * 0.26f * s, w.Color, glow: true);
                    for (int k = 0; k < 3; k++)
                        Shapes.Prim(PrimitiveType.Cylinder, pivot, new Vector3(0, 0, (0.35f + k * 0.12f) * s), new Vector3(0.52f, 0.02f, 0.52f) * s, new Color(0.8f, 0.5f, 0.2f))
                            .localRotation = Quaternion.Euler(90, 0, 0);
                    len = 1.15f;
                    break;
                case GunModel.Mortar:
                {
                    // Короткая толстая труба, задранная на 40° — снаряд уходит навесом
                    Shapes.Prim(PrimitiveType.Cube, pivot, new Vector3(0, -0.05f * s, 0.05f * s), new Vector3(0.6f, 0.4f, 0.7f) * s, dark);
                    var tilt = Shapes.Node("Tilt", pivot, new Vector3(0, 0.1f * s, 0.1f * s));
                    tilt.localRotation = Quaternion.Euler(-40, 0, 0);
                    Barrel(tilt, 0.42f * s, 0.95f * s, 0.05f * s, metal);
                    Shapes.Prim(PrimitiveType.Cylinder, tilt, new Vector3(0, 0, 1.0f * s), new Vector3(0.48f, 0.05f, 0.48f) * s, w.Color, glow: true)
                        .localRotation = Quaternion.Euler(90, 0, 0);
                    return Shapes.Node("Muzzle", tilt, new Vector3(0, 0, 1.15f * s));
                }
                case GunModel.Homing:
                    Shapes.Prim(PrimitiveType.Cube, pivot, new Vector3(0, 0, 0.1f * s), new Vector3(0.75f, 0.55f, 0.8f) * s, new Color(0.3f, 0.3f, 0.34f));
                    for (int x = -1; x <= 1; x++)
                    for (int y = -1; y <= 1; y += 2)
                        Shapes.Prim(PrimitiveType.Cube, pivot, new Vector3(0.22f * x * s, 0.12f * y * s, 0.51f * s), new Vector3(0.14f, 0.14f, 0.02f) * s, w.Color, glow: true);
                    Shapes.Prim(PrimitiveType.Cube, pivot, new Vector3(0, 0.33f * s, 0), new Vector3(0.2f, 0.1f, 0.4f) * s, w.Color, glow: true);
                    len = 0.6f;
                    break;
                default:
                    Shapes.Prim(PrimitiveType.Cube, pivot, new Vector3(0, 0, 0.1f * s), new Vector3(0.36f, 0.36f, 0.65f) * s, metal);
                    Barrel(pivot, 0.14f * s, 1.0f * s, 0.4f * s, dark);
                    len = 1.4f;
                    break;
            }
            return Shapes.Node("Muzzle", pivot, new Vector3(0, 0, len * s));
        }

        static void Barrel(Transform pivot, float diameter, float length, float start, Color c)
        {
            var b = Shapes.Prim(PrimitiveType.Cylinder, pivot, new Vector3(0, 0, start + length * 0.5f), new Vector3(diameter, length * 0.5f, diameter), c);
            b.localRotation = Quaternion.Euler(90, 0, 0);
        }

        // ---------------------------------------------------------------- Цикл
        void Update()
        {
            if (!Alive) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            var match = Match.I;
            if (match && !match.Over && Brain != null) Brain.Think(dt);
            else
            {
                MoveInput = Vector3.zero;
                FireInput = false;
            }

            // Корпус
            float yaw = Mathf.MoveTowardsAngle(transform.eulerAngles.y, HullYaw, TurnSpeed * dt);
            transform.rotation = Quaternion.Euler(0, yaw, 0);

            // Движение
            // Бег: тратит выносливость, восстанавливается через секунду после остановки бега
            bool moving = Vec.Flat(MoveInput).sqrMagnitude > 0.01f;
            if (!SprintInput || !moving || Stamina <= 0f) Sprinting = false;
            else if (Stamina > 0.15f) Sprinting = true; // стартовать бег можно только с запасом
            if (Sprinting)
            {
                Stamina = Mathf.Max(0f, Stamina - dt / SprintDuration);
                staminaRegenAt = Time.time + 1f;
            }
            else if (Time.time >= staminaRegenAt) Stamina = Mathf.Min(1f, Stamina + dt / StaminaRegenTime);

            bool grounded = Cc.isGrounded;
            airTime = grounded ? 0f : airTime + dt;

            Vector3 move = Vector3.ClampMagnitude(Vec.Flat(MoveInput), 1f) *
                           (Def.Speed * (Sprinting ? SprintMultiplier : 1f) * (Flying ? 1.3f : 1f) * (Overdrive ? OverdriveSpeedMult : 1f));
            if (Time.time < dashUntil) move += dashVel;
            if (grounded && velY < 0) velY = -2f;
            velY -= Gravity * dt;

            // Полёт: держишь прыжок в воздухе — ранец тянет вверх, пока есть топливо
            bool wasFlying = Flying;
            Flying = FlyInput && !grounded && airTime > 0.15f && Fuel > 0f;
            if (Flying)
            {
                if (!wasFlying) FlightCount++;
                Fuel = Mathf.Max(0f, Fuel - dt / FlightDuration);
                fuelRegenAt = Time.time + 0.5f;
                velY = Mathf.MoveTowards(velY, FlyClimbSpeed, 45f * dt);
            }
            else if (grounded && Time.time >= fuelRegenAt) Fuel = Mathf.Min(1f, Fuel + dt / FuelRegenTime);
            if (transform.position.y > Arena.Ceiling && velY > 0) velY = 0f;
            Vector3 before = transform.position;
            Cc.Move((move + Vector3.up * velY) * dt);
            Velocity = (transform.position - before) / dt;

            // Торс и стволы смотрят на точку прицела
            Vector3 toAim = Vec.Flat(AimPoint - torso.position);
            if (toAim.sqrMagnitude > 0.01f)
                torsoYaw = Mathf.MoveTowardsAngle(torsoYaw, Quaternion.LookRotation(toAim).eulerAngles.y, TorsoTurnSpeed * dt);
            torso.rotation = Quaternion.Euler(0, torsoYaw, 0);
            foreach (var gp in gunPivots)
            {
                Vector3 local = torso.InverseTransformDirection(AimPoint - gp.position);
                if (local.z < 0.3f) local.z = 0.3f;
                gp.localRotation = Quaternion.LookRotation(local);
            }

            // Стрельба (только если торс довернулся)
            foreach (var w in Weapons)
            {
                w.Tick(dt);
                if (w.Spinner && Time.time - w.LastShot < 0.25f) w.Spinner.Rotate(0, 0, 1300f * dt, Space.Self);
            }
            bool facing = toAim.sqrMagnitude < 0.01f || Vector3.Angle(torso.forward, toAim) < 25f;
            if (FireInput && facing && !Stunned)
            {
                float dist = Vector3.Distance(torso.position, AimPoint);
                foreach (var w in Weapons)
                {
                    if (Brain is BotBrain && dist > w.Def.Range) continue; // боты (и автопилот) не тратят патроны впустую
                    if (w.TryFire(this, AimPoint)) LastFireTime = Time.time;
                }
            }

            UpdateSwing();

            // Способности
            if (Repairing) Hp = Mathf.Min(MaxHp, Hp + MaxHp * 0.35f / 3f * dt);
            if (Healing) Hp = Mathf.Min(MaxHp, Hp + MaxHp * MedkitHeal / MedkitTime * dt);
            shieldFx.gameObject.SetActive(ShieldActive);
            repairFx.gameObject.SetActive(Repairing || Healing);
            if (Repairing || Healing) repairFx.localScale = Vector3.one * (0.4f + 0.15f * Mathf.Sin(Time.time * 12f)) * Def.Scale;
            jetFx.gameObject.SetActive(Flying || (Def.Ability == AbilityType.JumpJet ? !Cc.isGrounded : Time.time < dashUntil));
            jetFx.localScale = Vector3.one * (Flying ? 1.3f + 0.3f * Mathf.Sin(Time.time * 40f) : 1f);
            overdriveFx.gameObject.SetActive(Overdrive);
            stunFx.gameObject.SetActive(Stunned);
            if (Stunned) stunFx.localRotation = Quaternion.Euler(0, Time.time * 400f, 0);
            if (hoverFx)
            {
                float hp = 1f + 0.12f * Mathf.Sin(Time.time * 9f);
                hoverFx.localScale = new Vector3(1.2f * hp, 0.04f, 1.2f * hp) * Def.Scale;
            }

            // Откат ствола гаубицы после выстрела
            float kick = Mathf.Clamp01(1f - (Time.time - howitzerKickAt) / 0.5f);
            howitzerPivot.localPosition = howitzerBase + howitzerPivot.localRotation * Vector3.back * (kick * 0.45f * Def.Scale);

            AnimateLegs(dt);

            if (transform.position.y < -30f) Die(lastAttacker, lastWeapon);
        }

        void AnimateLegs(float dt)
        {
            float speed = Vec.Flat(Velocity).magnitude;
            float dir = Vector3.Dot(Velocity, transform.forward) >= 0 ? 1f : -1f;
            walkPhase += speed * dt * 1.6f / Def.Scale * dir;
            float amp = Mathf.Clamp01(speed / 3f);
            for (int i = 0; i < legs.Count; i++)
            {
                float ph = walkPhase + (i % 2 == 0 ? 0 : Mathf.PI);
                if (Def.Chassis == Chassis.Spider)
                    legs[i].localRotation = Quaternion.Euler(Mathf.Max(0, Mathf.Sin(ph)) * -12f * amp, legBaseYaw[i] + Mathf.Cos(ph) * 12f * amp, 0);
                else
                    legs[i].localRotation = Quaternion.Euler(Mathf.Sin(ph) * 32f * amp, 0, 0);
            }
        }

        // ---------------------------------------------------------------- Действия
        /// <summary>
        /// Прыжок с земли. Если прямо по курсу препятствие до 7 м — рассчитанный прыжок через него
        /// (высота + разгон вперёд), иначе обычный прыжок.
        /// </summary>
        public bool Jump()
        {
            if (!Alive || !Cc.isGrounded) return false;
            Vector3 dir = Vec.Flat(MoveInput).sqrMagnitude > 0.01f ? Vec.Flat(MoveInput).normalized : Vec.Flat(transform.forward).normalized;
            if (FindVault(dir, out float h, out float wallDist))
            {
                float g = Gravity;
                velY = Mathf.Sqrt(2f * g * (h + 1.2f));
                float tUp = velY / g;
                dashVel = dir * Mathf.Max(6f, (wallDist + 2.5f + Cc.radius) / (tUp * 1.1f));
                dashUntil = Time.time + tUp * 1.7f;
                VaultCount++;
                Fx.Blob(transform.position, new Color(1f, 0.6f, 0.2f), 2f, 0.2f, 0.3f);
                return true;
            }
            velY = JumpSpeed;
            return true;
        }

        /// <summary>Есть ли по направлению dir препятствие, которое можно перепрыгнуть (выше 0.4 м и не выше 7 м).</summary>
        public bool CanVaultAhead(Vector3 dir) => Cc.isGrounded && FindVault(Vec.Flat(dir).normalized, out _, out _);

        bool FindVault(Vector3 dir, out float height, out float wallDist)
        {
            height = wallDist = 0f;
            Vector3 feet = transform.position;
            if (!Phys.Raycast(feet + Vector3.up * 0.6f, dir, Cc.radius + 4.5f, Cc, out var wall) || wall.collider.GetComponent<Robot>())
                return false;
            // Верх препятствия — лучом сверху вниз чуть за точкой касания. Если стартуем внутри высокого здания,
            // луч его не видит и попадает в землю → высота ~0 → не перепрыгиваем.
            float probeH = MaxVaultHeight + 1.5f;
            Vector3 probe = new Vector3(wall.point.x, feet.y + probeH, wall.point.z) + dir * 0.4f;
            if (!Phys.Raycast(probe, Vector3.down, probeH + 0.5f, Cc, out var top)) return false;
            height = top.point.y - feet.y;
            wallDist = wall.distance;
            return height > 0.4f && height <= MaxVaultHeight;
        }

        /// <summary>Гаубица: навесной снаряд точно в точку прицела (до 260 м), красный круг-предупреждение на месте падения.</summary>
        public bool FireHowitzer()
        {
            if (!Alive || Stunned || Time.time < howitzerReadyAt) return false;
            howitzerReadyAt = Time.time + Catalog.HowitzerCooldown;
            var w = Catalog.Howitzer;
            float g = w.Gravity * World.GravityMult;
            Vector3 origin = howitzerMuzzle.position;
            Vector3 target = AimPoint;
            Vector3 flat = Vec.Flat(target - origin);
            if (flat.magnitude > Catalog.HowitzerMaxRange || target.y > transform.position.y + 30f)
                target = new Vector3(origin.x, transform.position.y, origin.z) + flat.normalized * Mathf.Min(flat.magnitude, Catalog.HowitzerMaxRange);
            Vector3 delta = target - origin;
            float t = Mathf.Clamp(Vec.Flat(delta).magnitude / 45f, 1.6f, 4.5f);
            Vector3 vel = delta / t + Vector3.up * (0.5f * g * t);
            Projectiles.SpawnVel(this, origin, vel, w);
            Fx.Disc(target, w.Splash, new Color(1f, 0.15f, 0.1f), t);
            Fx.Blob(origin, w.Color, 2.5f, 0.4f, 0.25f);
            Fx.Blob(origin, new Color(0.25f, 0.25f, 0.25f), 1.5f, 3f, 0.8f, Vector3.up * 2f, false);
            howitzerKickAt = Time.time;
            LastFireTime = Time.time;
            HowitzerCount++;
            return true;
        }

        public bool UseAbility()
        {
            if (!Alive || Time.time < abilityReadyAt) return false;
            abilityReadyAt = Time.time + Def.AbilityCooldown;
            AbilityCount++;
            Vector3 dir = Vec.Flat(MoveInput).sqrMagnitude > 0.01f ? Vec.Flat(MoveInput).normalized : transform.forward;
            switch (Def.Ability)
            {
                case AbilityType.Dash:
                    dashVel = dir * 24f;
                    dashUntil = Time.time + 0.35f;
                    Fx.Blob(transform.position + Vector3.up, new Color(1f, 0.6f, 0.2f), 1.5f, 0.2f, 0.3f);
                    break;
                case AbilityType.Shield:
                    shieldUntil = Time.time + 5f;
                    break;
                case AbilityType.Repair:
                    repairUntil = Time.time + 3f;
                    break;
                case AbilityType.JumpJet:
                    velY = 14f;
                    dashVel = dir * 7f;
                    dashUntil = Time.time + 1.3f;
                    Fx.Blob(transform.position, new Color(1f, 0.55f, 0.1f), 2.5f, 0.3f, 0.4f);
                    break;
                case AbilityType.Overdrive:
                    overdriveUntil = Time.time + OverdriveTime;
                    Fx.Blob(Center, new Color(1f, 0.3f, 0.1f), 3f * Def.Scale, 0.5f, 0.3f);
                    break;
                case AbilityType.Emp:
                    EmpBlast();
                    break;
                case AbilityType.Blink:
                    Blink(dir);
                    break;
                case AbilityType.Turret:
                    Turret.Deploy(this, transform.position + Vec.Flat(torso.forward).normalized * (2.8f * Def.Scale));
                    break;
            }
            return true;
        }

        public void Stun(float time) => stunnedUntil = Mathf.Max(stunnedUntil, Time.time + time);

        /// <summary>ЭМИ: урон всем врагам в радиусе и оглушение — 3 с без основного оружия и гаубицы.</summary>
        void EmpBlast()
        {
            var m = Match.I;
            Fx.Blob(Center, Catalog.Emp.Color, 2f, Catalog.EmpRadius * 2f, 0.35f);
            Fx.Disc(transform.position, Catalog.EmpRadius, Catalog.Emp.Color, 0.3f);
            if (!m) return;
            foreach (var p in m.Pilots)
            {
                var e = p.Body;
                if (!e || !e.Alive || !m.AreEnemies(Pilot, p)) continue;
                if (Vector3.Distance(e.Center, Center) > Catalog.EmpRadius + e.Cc.radius) continue;
                Fx.Beam(Center, e.Center, Catalog.Emp.Color, 0.25f, 3);
                m.Damage(e, Catalog.EmpDamage, Pilot, Catalog.Emp, e.Center);
                if (e && e.Alive) e.Stun(Catalog.EmpStun);
            }
        }

        /// <summary>Телепорт на 24 м по направлению движения — до первой стены, не за пределы арены.</summary>
        void Blink(Vector3 dir)
        {
            dir = Vec.Flat(dir).normalized;
            float dist = BlinkDistance;
            Vector3 from = transform.position;
            if (Phys.SphereCast(Center, Cc.radius * 0.9f, dir, dist, Cc, out var hit) && hit.distance > 0f)
                dist = Mathf.Max(0f, hit.distance - Cc.radius - 0.3f);
            Vector3 to = from + dir * dist;
            float lim = Arena.Half - Cc.radius - 1.5f;
            to.x = Mathf.Clamp(to.x, -lim, lim);
            to.z = Mathf.Clamp(to.z, -lim, lim);
            Fx.Blob(Center, new Color(1f, 0.5f, 0.15f), 3f * Def.Scale, 0.2f, 0.35f);
            Cc.enabled = false;
            transform.position = to;
            Cc.enabled = true;
            Fx.Blob(Center, new Color(1f, 0.8f, 0.3f), 0.5f, 3.5f * Def.Scale, 0.35f);
        }

        /// <summary>Удар мечом: короткий выпад вперёд + дуга 150° перед торсом.</summary>
        public bool Swing()
        {
            if (!Alive || Time.time < meleeReadyAt) return false;
            meleeReadyAt = Time.time + MeleeCooldown;
            swingStart = Time.time;
            meleeHitDone = false;
            dashVel = Vec.Flat(torso.forward).normalized * 12f;
            dashUntil = Time.time + 0.18f;
            return true;
        }

        void UpdateSwing()
        {
            float k = (Time.time - swingStart) / SwingTime;
            if (k >= 1f)
            {
                swordPivot.localRotation = Quaternion.Slerp(swordPivot.localRotation, SwordSheathed, 1f - Mathf.Exp(-12f * Time.deltaTime));
                return;
            }
            swordPivot.localRotation = Quaternion.Euler(12f, Mathf.Lerp(-110f, 110f, Mathf.SmoothStep(0, 1, k)), 0);
            if (!meleeHitDone && k >= 0.35f)
            {
                meleeHitDone = true;
                MeleeHit();
            }
        }

        void MeleeHit()
        {
            var m = Match.I;
            if (!m) return;
            Vector3 fwd = Vec.Flat(torso.forward).normalized;
            foreach (var p in m.Pilots)
            {
                var e = p.Body;
                if (!e || !e.Alive || !m.AreEnemies(Pilot, p)) continue;
                Vector3 to = Vec.Flat(e.Center - torso.position);
                if (to.magnitude - e.Cc.radius > MeleeReach || Vector3.Angle(fwd, to) > 75f) continue;
                Vector3 hitPoint = e.Center - to.normalized * e.Cc.radius;
                m.Damage(e, Catalog.Sword.Damage, Pilot, Catalog.Sword, hitPoint);
                Fx.Blob(hitPoint, Catalog.Sword.Color, 1.6f, 0.2f, 0.2f);
            }
        }

        /// <summary>Граната по баллистике точно в точку прицела (не дальше 55 м).</summary>
        public bool ThrowGrenade()
        {
            if (!Alive || Grenades <= 0 || Time.time < grenadeReadyAt) return false;
            grenadeReadyAt = Time.time + GrenadeCooldown;
            Grenades--;
            var g = Catalog.Grenade;
            Vector3 origin = torso.position + Vector3.up * (1.2f * Def.Scale) + torso.forward * (0.8f * Def.Scale);
            Vector3 target = AimPoint;
            Vector3 flat = Vec.Flat(target - origin);
            if (flat.magnitude > 55f) target = new Vector3(origin.x, transform.position.y, origin.z) + flat.normalized * 55f;
            Vector3 delta = target - origin;
            float t = Mathf.Clamp(Vec.Flat(delta).magnitude / 24f, 0.45f, 2.2f);
            Vector3 vel = delta / t + Vector3.up * (0.5f * g.Gravity * World.GravityMult * t);
            Projectiles.SpawnVel(this, origin, vel, g);
            return true;
        }

        /// <summary>Аптечка игрока [X]: в любой момент, с откатом. Боты этим не пользуются — только дропом.</summary>
        public bool UseMedkit()
        {
            if (Time.time < medkitReadyAt || !ApplyMedkit()) return false;
            medkitReadyAt = Time.time + MedkitCooldown;
            MedkitCount++;
            return true;
        }

        /// <summary>Щит игрока [C]: в любой момент, с откатом. Боты этим не пользуются — только дропом.</summary>
        public bool UseShieldItem()
        {
            if (Time.time < shieldItemReadyAt || !ApplyShield()) return false;
            shieldItemReadyAt = Time.time + ShieldItemCooldown;
            ShieldItemCount++;
            return true;
        }

        /// <summary>Эффект аптечки: +40% прочности за 1 с. При полном здоровье не срабатывает (дроп остаётся лежать).</summary>
        public bool ApplyMedkit()
        {
            if (!Alive || Hp >= MaxHp) return false;
            medkitUntil = Time.time + MedkitTime;
            Fx.Blob(Center, new Color(0.3f, 1f, 0.4f), 3f * Def.Scale, 0.5f, 0.35f);
            return true;
        }

        /// <summary>Эффект щита: −70% входящего урона на 4 с (тот же энергощит, что у Гризли).</summary>
        public bool ApplyShield()
        {
            if (!Alive) return false;
            shieldUntil = Mathf.Max(shieldUntil, Time.time + ShieldItemTime);
            return true;
        }

        public void RepairFull() => Hp = MaxHp;

        /// <summary>Возвращает фактически нанесённый урон.</summary>
        public float TakeDamage(float dmg, Pilot attacker, WeaponDef weapon, Vector3 point)
        {
            if (!Alive || Invulnerable) return 0;
            if (ShieldActive) dmg *= 0.3f;
            dmg = Mathf.Min(dmg, Hp);
            Hp -= dmg;
            LastDamagedTime = Time.time;
            if (attacker != null)
            {
                lastAttacker = attacker;
                lastWeapon = weapon;
            }
            if (Hp <= 0.01f) Die(attacker ?? lastAttacker, weapon ?? lastWeapon);
            return dmg;
        }

        void Die(Pilot killer, WeaponDef weapon)
        {
            if (!Alive) return;
            Alive = false;
            Hp = 0;
            Fx.RobotExplosion(Center, Def.Scale, Pilot.Color);
            Match.I?.OnRobotKilled(this, killer, weapon);
            Destroy(gameObject);
        }
    }
}
