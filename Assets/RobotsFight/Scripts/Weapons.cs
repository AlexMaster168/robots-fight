using System.Collections.Generic;
using UnityEngine;

namespace RobotsFight
{
    /// <summary>Оружие без магазинов и перезарядки: темп стрельбы ограничен только скорострельностью.</summary>
    public class Weapon
    {
        public readonly WeaponDef Def;
        public readonly Transform Muzzle;
        public Transform Spinner;          // блок стволов минигана
        public float LastShot = -99f;

        /// <summary>Готовность к следующему выстрелу, 0..1 (для HUD у медленных пушек).</summary>
        public float Readiness => cooldown <= 0 ? 1f : 1f - cooldown * Def.FireRate;

        float cooldown;

        public Weapon(WeaponDef def, Transform muzzle)
        {
            Def = def;
            Muzzle = muzzle;
        }

        public void Tick(float dt)
        {
            if (cooldown > 0) cooldown -= dt;
        }

        public bool TryFire(Robot owner, Vector3 aimPoint)
        {
            if (cooldown > 0) return false;
            cooldown += 1f / (Def.FireRate * (owner.Overdrive ? Robot.OverdriveFireMult : 1f));
            LastShot = Time.time;

            Vector3 origin = Muzzle.position;
            if (Def.Gravity > 0)
            {
                // Миномёт: навесом точно в точку прицела (с разбросом в метрах), не дальше Range
                Vector3 target = aimPoint + Vec.Flat(Random.insideUnitSphere) * Def.Spread;
                Vector3 flat = Vec.Flat(target - origin);
                if (flat.magnitude > Def.Range) target = new Vector3(origin.x, owner.transform.position.y, origin.z) + flat.normalized * Def.Range;
                Vector3 delta = target - origin;
                float t = Mathf.Clamp(Vec.Flat(delta).magnitude / Def.Speed, 0.8f, 4.5f);
                Projectiles.SpawnVel(owner, origin, delta / t + Vector3.up * (0.5f * Def.Gravity * World.GravityMult * t), Def);
            }
            else
            {
                Vector3 dir = (aimPoint - origin).normalized;
                for (int i = 0; i < Def.Pellets; i++)
                    Projectiles.Spawn(owner, origin, Spread(dir, Def.Spread), Def, aimPoint);
            }
            Fx.Blob(origin, Def.Color, Def.Size * 3f, Def.Size * 0.5f, 0.07f);
            return true;
        }

        public static Vector3 Spread(Vector3 dir, float degrees)
        {
            if (degrees <= 0) return dir;
            Vector3 right = Vector3.Cross(Vector3.up, dir);
            if (right.sqrMagnitude < 0.001f) right = Vector3.right;
            right.Normalize();
            Vector3 up = Vector3.Cross(dir, right);
            Vector2 r = Random.insideUnitCircle * Mathf.Tan(degrees * Mathf.Deg2Rad);
            return (dir + right * r.x + up * r.y).normalized;
        }
    }

    /// <summary>Все снаряды матча. Каждый кадр — свип-рейкаст на длину шага, так быстрые снаряды не пролетают сквозь цели.</summary>
    public class Projectiles : MonoBehaviour
    {
        static Projectiles I;

        class Shot
        {
            public Pilot Owner;
            public Collider OwnerCol;
            public WeaponDef Def;
            public Vector3 Pos, Vel;
            public float Traveled, Age;
            public Transform Vis;
            public Robot Target; // для самонаводящихся
        }

        readonly List<Shot> live = new();
        readonly Dictionary<WeaponDef, Stack<Transform>> pool = new();

        void Awake() => I = this;

        public static void Clear()
        {
            if (!I) return;
            foreach (var s in I.live) I.Release(s);
            I.live.Clear();
        }
        void OnDestroy()
        {
            if (I == this) I = null;
        }

        public static void Spawn(Robot owner, Vector3 pos, Vector3 dir, WeaponDef def, Vector3? aim = null) =>
            SpawnVel(owner, pos, dir * def.Speed, def, aim);

        public static void SpawnVel(Robot owner, Vector3 pos, Vector3 vel, WeaponDef def, Vector3? aim = null)
        {
            if (!I) return;
            var s = new Shot
            {
                Owner = owner.Pilot, OwnerCol = owner.Cc, Def = def, Pos = pos, Vel = vel, Vis = I.TakeVis(def),
            };
            if (def.Homing > 0) s.Target = PickHomingTarget(owner.Pilot, pos, aim ?? pos + vel);
            s.Vis.SetPositionAndRotation(pos, Quaternion.LookRotation(vel));
            if (def.Model == GunModel.Flamer) s.Vis.localScale = Vector3.one * def.Size;
            I.live.Add(s);
        }

        /// <summary>Цель для умной ракеты: враг ближе всех к точке прицела (в радиусе 30 м от неё).</summary>
        static Robot PickHomingTarget(Pilot owner, Vector3 from, Vector3 aim)
        {
            var m = Match.I;
            if (!m) return null;
            Robot best = null;
            float bestD = 30f;
            foreach (var p in m.Pilots)
            {
                var e = p.Body;
                if (!e || !e.Alive || !m.AreEnemies(owner, p)) continue;
                float d = Vector3.Distance(e.Center, aim);
                if (d < bestD && Vector3.Distance(from, e.Center) > 4f)
                {
                    bestD = d;
                    best = e;
                }
            }
            return best;
        }

        Transform TakeVis(WeaponDef def)
        {
            if (!pool.TryGetValue(def, out var stack)) pool[def] = stack = new Stack<Transform>();
            while (stack.Count > 0)
            {
                var t = stack.Pop();
                if (!t) continue;
                t.gameObject.SetActive(true);
                return t;
            }
            float len = def.Model switch
            {
                GunModel.Rail => 6f,
                GunModel.Autocannon => 2.5f,
                GunModel.Rockets => 3f,
                GunModel.Grenade => 1f,
                GunModel.Howitzer => 1.8f,
                GunModel.Laser => 9f,
                GunModel.Minigun => 3f,
                GunModel.Homing => 2.5f,
                GunModel.Flamer => 1f,
                GunModel.Tesla => 1f,
                _ => 1.5f,
            };
            var v = Shapes.Prim(PrimitiveType.Sphere, transform, Vector3.zero, new Vector3(def.Size, def.Size, def.Size * len), def.Color, glow: true);
            v.name = "Shot";
            return v;
        }

        void Release(Shot s)
        {
            if (!s.Vis) return;
            s.Vis.gameObject.SetActive(false);
            pool[s.Def].Push(s.Vis);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0) return;
            for (int i = live.Count - 1; i >= 0; i--)
            {
                var s = live[i];
                s.Age += dt;
                if (s.Def.Gravity > 0) s.Vel += Vector3.down * (s.Def.Gravity * World.GravityMult * dt);
                if (s.Def.Homing > 0 && s.Age > 0.15f)
                {
                    if (s.Target && s.Target.Alive)
                    {
                        Vector3 want = (s.Target.Center - s.Pos).normalized * s.Def.Speed;
                        s.Vel = Vector3.RotateTowards(s.Vel, want, s.Def.Homing * Mathf.Deg2Rad * dt, 0f);
                    }
                    if (s.Vis && s.Vel.sqrMagnitude > 0.01f) s.Vis.rotation = Quaternion.LookRotation(s.Vel);
                }
                else if (s.Def.Gravity > 0 && s.Vis && s.Vel.sqrMagnitude > 0.01f) s.Vis.rotation = Quaternion.LookRotation(s.Vel);
                Vector3 step = s.Vel * dt;
                float len = step.magnitude;
                bool done = false;
                if (s.Def.Fuse > 0 && s.Age >= s.Def.Fuse)
                {
                    Impact(s, s.Pos, null);
                    done = true;
                }
                else if (len > 0f && Phys.Raycast(s.Pos, step / len, len, s.OwnerCol, out var hit))
                {
                    Impact(s, hit.point, hit.collider);
                    done = true;
                }
                else
                {
                    s.Pos += step;
                    s.Traveled += len;
                    if (s.Pos.y < -5f) done = true; // улетел под карту
                    // Огнемёт: струя растёт и гаснет
                    if (s.Def.Model == GunModel.Flamer && s.Vis)
                        s.Vis.localScale = Vector3.one * (s.Def.Size * (1f + 2.2f * s.Traveled / s.Def.Range));
                    if (s.Def.Gravity <= 0 && s.Traveled > s.Def.Range)
                    {
                        if (s.Def.Splash > 0) Impact(s, s.Pos, null);
                        done = true;
                    }
                }

                if (done)
                {
                    Release(s);
                    live[i] = live[live.Count - 1];
                    live.RemoveAt(live.Count - 1);
                }
                else if (s.Vis) s.Vis.position = s.Pos;
            }
        }

        static void Impact(Shot s, Vector3 point, Collider col)
        {
            Robot direct = col ? col.GetComponent<Robot>() : null;
            if (direct) Match.I.Damage(direct, s.Def.Damage, s.Owner, s.Def, point);
            else if (col && col.GetComponentInParent<Turret>() is { } turret) turret.Hit(s.Def.Damage, s.Owner);
            if (direct && s.Def.Chain > 0) Chain(s, direct, point);
            if (s.Def.Splash > 0)
            {
                Fx.Explosion(point, s.Def.Splash, s.Def.Color);
                Phys.Splash(point, s.Def.Splash, s.Def.Damage * 0.6f, s.Owner, s.Def, direct);
            }
            else Fx.Blob(point, s.Def.Color, s.Def.Size * 3f, 0.05f, 0.15f);
        }

        /// <summary>Тесла: молния перескакивает на ближайших ещё не задетых врагов, каждый следующий удар на 35% слабее.</summary>
        static void Chain(Shot s, Robot first, Vector3 point)
        {
            var m = Match.I;
            var hit = new List<Robot> { first };
            Vector3 from = point;
            Robot cur = first;
            float dmg = s.Def.Damage;
            Fx.Beam(s.Pos, point, s.Def.Color, 0.12f);
            for (int k = 0; k < s.Def.Chain; k++)
            {
                Robot next = null;
                float best = s.Def.ChainRange;
                foreach (var p in m.Pilots)
                {
                    var e = p.Body;
                    if (!e || !e.Alive || hit.Contains(e) || !m.AreEnemies(s.Owner, p)) continue;
                    float d = Vector3.Distance(cur.Center, e.Center);
                    if (d < best)
                    {
                        best = d;
                        next = e;
                    }
                }
                if (!next) break;
                dmg *= 0.65f;
                Fx.Beam(from, next.Center, s.Def.Color, 0.25f);
                m.Damage(next, dmg, s.Owner, s.Def, next.Center);
                Fx.Blob(next.Center, s.Def.Color, 1.6f, 0.2f, 0.2f);
                hit.Add(next);
                from = next.Center;
                cur = next;
            }
        }
    }

    /// <summary>Простые эффекты: светящиеся сферы, дым, обломки. Пул, чтобы не спамить аллокациями.</summary>
    public class Fx : MonoBehaviour
    {
        static readonly Stack<Fx> pool = new();
        Renderer rend;
        float life, age;
        Vector3 startScale, endScale, vel;
        bool pooled, pulse;

        static Transform Root => Match.I ? Match.I.transform : null;

        public static void Blob(Vector3 pos, Color c, float startSize, float endSize, float life, Vector3 vel = default, bool glow = true)
        {
            if (!Root) return;
            Fx f = null;
            while (pool.Count > 0 && !f) f = pool.Pop();
            if (!f)
            {
                var t = Shapes.Prim(PrimitiveType.Sphere, Root, Vector3.zero, Vector3.one, c, glow: glow);
                t.name = "Fx";
                f = t.gameObject.AddComponent<Fx>();
                f.rend = t.GetComponent<Renderer>();
                f.rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                f.pooled = true;
            }
            f.gameObject.SetActive(true);
            f.rend.sharedMaterial = Mats.Get(c, glow);
            f.transform.position = pos;
            f.startScale = Vector3.one * startSize;
            f.endScale = Vector3.one * endSize;
            f.transform.localScale = f.startScale;
            f.life = life;
            f.age = 0;
            f.vel = vel;
        }

        public static void Explosion(Vector3 pos, float radius, Color c)
        {
            Blob(pos, new Color(1f, 0.75f, 0.3f), radius * 0.4f, radius * 1.8f, 0.25f);
            Blob(pos, c, radius * 0.3f, radius * 1.2f, 0.35f);
            Blob(pos + Vector3.up * 0.5f, new Color(0.2f, 0.2f, 0.2f), radius * 0.35f, radius * 0.1f, 0.9f, Vector3.up * 3f, false);
        }

        /// <summary>Ломаная молния/луч из a в b: несколько светящихся отрезков со смещёнными изломами.</summary>
        public static void Beam(Vector3 a, Vector3 b, Color c, float life, int segments = 4)
        {
            if (!Root) return;
            Vector3 prev = a;
            for (int i = 1; i <= segments; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, i / (float)segments);
                if (i < segments) p += Random.insideUnitSphere * (Vector3.Distance(a, b) * 0.06f);
                Vector3 d = p - prev;
                if (d.sqrMagnitude > 0.0001f)
                {
                    var t = Shapes.Prim(PrimitiveType.Cube, Root, (prev + p) * 0.5f, new Vector3(0.12f, 0.12f, d.magnitude), c, glow: true);
                    t.rotation = Quaternion.LookRotation(d);
                    t.name = "Beam";
                    t.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    var f = t.gameObject.AddComponent<Fx>();
                    f.life = life;
                    f.startScale = t.localScale;
                    f.endScale = new Vector3(0.02f, 0.02f, d.magnitude);
                }
                prev = p;
            }
        }

        /// <summary>Плоский пульсирующий круг на земле (предупреждение о прилёте гаубицы).</summary>
        public static void Disc(Vector3 pos, float radius, Color c, float life)
        {
            if (!Root) return;
            var t = Shapes.Prim(PrimitiveType.Cylinder, Root, new Vector3(pos.x, pos.y + 0.06f, pos.z),
                new Vector3(radius * 2f, 0.02f, radius * 2f), c, glow: true);
            t.name = "WarnDisc";
            t.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var f = t.gameObject.AddComponent<Fx>();
            f.life = life;
            f.startScale = f.endScale = t.localScale;
            f.pulse = true;
        }

        public static void RobotExplosion(Vector3 center, float scale, Color c)
        {
            if (!Root) return;
            Explosion(center, 5f * scale, new Color(1f, 0.4f, 0.1f));
            for (int i = 0; i < 8; i++)
            {
                var t = Shapes.Prim(PrimitiveType.Cube, Root, center + Random.insideUnitSphere * scale,
                    Vector3.one * Random.Range(0.3f, 0.8f) * scale, i % 3 == 0 ? c : new Color(0.2f, 0.2f, 0.22f), collider: true);
                t.name = "Debris";
                var rb = t.gameObject.AddComponent<Rigidbody>();
                rb.mass = 50f;
                rb.linearVelocity = (Random.insideUnitSphere + Vector3.up * 1.2f) * 9f;
                rb.angularVelocity = Random.insideUnitSphere * 10f;
                var f = t.gameObject.AddComponent<Fx>();
                f.life = 5f;
                f.startScale = f.endScale = t.localScale;
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            age += dt;
            if (age >= life)
            {
                if (pooled)
                {
                    gameObject.SetActive(false);
                    pool.Push(this);
                }
                else Destroy(gameObject);
                return;
            }
            float k = age / life;
            transform.localScale = Vector3.Lerp(startScale, endScale, k);
            if (pulse)
            {
                // Сжимающееся кольцо-таймер: чем ближе прилёт, тем быстрее мигает
                float p = 0.85f + 0.15f * Mathf.Sin(age * (8f + 30f * k));
                transform.localScale = new Vector3(startScale.x * p, startScale.y, startScale.z * p);
            }
            if (vel != Vector3.zero) transform.position += vel * dt;
        }
    }
}
