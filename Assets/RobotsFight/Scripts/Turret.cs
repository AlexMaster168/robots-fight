using UnityEngine;

namespace RobotsFight
{
    /// <summary>
    /// Турель Бастиона: стоит 15 с, сама бьёт ближайшего видимого врага в радиусе 90 м.
    /// Прочность 900 — её можно сбить. Пропадает, если хозяин уничтожен.
    /// </summary>
    public class Turret : MonoBehaviour
    {
        public const float Life = 15f, MaxHp = 900f;
        public static int DeployedCount;

        Robot owner;
        Transform head, muzzle;
        float hp = MaxHp, dieAt, cooldown, retargetIn;
        Robot target;

        public static Turret Deploy(Robot owner, Vector3 pos)
        {
            var m = Match.I;
            if (!m) return null;
            // Не ставим внутрь стены: если место занято — прямо у ног
            if (Physics.CheckSphere(pos + Vector3.up * 1.2f, 0.9f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                pos = owner.transform.position - Vec.Flat(owner.transform.forward).normalized * 2.5f;
            pos.y = owner.transform.position.y;

            var go = new GameObject($"Turret_{owner.Pilot.Name}");
            go.transform.SetParent(m.transform, false);
            go.transform.position = pos;
            var t = go.AddComponent<Turret>();
            t.owner = owner;
            t.dieAt = Time.time + Life;
            t.Build(owner.Pilot.Color);
            DeployedCount++;
            Fx.Blob(pos + Vector3.up, Catalog.TurretGun.Color, 2.5f, 0.3f, 0.3f);
            return t;
        }

        void Build(Color team)
        {
            var dark = new Color(0.16f, 0.17f, 0.19f);
            var metal = new Color(0.42f, 0.44f, 0.47f);
            var tr = transform;
            for (int i = 0; i < 3; i++)
            {
                var leg = Shapes.Prim(PrimitiveType.Cube, tr, new Vector3(0, 0.35f, 0), new Vector3(0.18f, 0.18f, 1.6f), dark);
                leg.localRotation = Quaternion.Euler(20, i * 120f, 0);
            }
            Shapes.Prim(PrimitiveType.Cube, tr, new Vector3(0, 0.75f, 0), new Vector3(0.9f, 0.9f, 0.9f), Color.Lerp(team, metal, 0.4f), collider: true);
            head = Shapes.Node("Head", tr, new Vector3(0, 1.45f, 0));
            Shapes.Prim(PrimitiveType.Cube, head, Vector3.zero, new Vector3(0.75f, 0.5f, 0.85f), metal);
            Shapes.Prim(PrimitiveType.Cube, head, new Vector3(0, 0.28f, -0.1f), new Vector3(0.5f, 0.08f, 0.5f), team, glow: true);
            for (int i = -1; i <= 1; i += 2)
            {
                var b = Shapes.Prim(PrimitiveType.Cylinder, head, new Vector3(0.16f * i, 0, 0.8f), new Vector3(0.12f, 0.45f, 0.12f), dark);
                b.localRotation = Quaternion.Euler(90, 0, 0);
            }
            Shapes.Prim(PrimitiveType.Sphere, head, new Vector3(0, 0.05f, 0.43f), Vector3.one * 0.18f, Catalog.TurretGun.Color, glow: true);
            muzzle = Shapes.Node("Muzzle", head, new Vector3(0, 0, 1.4f));
        }

        public void Hit(float dmg, Pilot attacker)
        {
            if (owner && attacker != null && !Match.I.AreEnemies(attacker, owner.Pilot)) return;
            hp -= dmg;
            if (hp <= 0) Die();
        }

        void Die()
        {
            if (!this) return;
            Fx.Explosion(transform.position + Vector3.up, 3f, new Color(1f, 0.5f, 0.2f));
            Destroy(gameObject);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0) return;
            var m = Match.I;
            if (!m || m.Over || !owner || !owner.Alive || Time.time >= dieAt)
            {
                Die();
                return;
            }

            retargetIn -= dt;
            if (retargetIn <= 0 || !target || !target.Alive)
            {
                retargetIn = 0.4f;
                target = FindTarget(m);
            }

            cooldown -= dt;
            if (!target) return;
            Vector3 to = target.Center - head.position;
            head.rotation = Quaternion.RotateTowards(head.rotation, Quaternion.LookRotation(to), 360f * dt);
            if (cooldown <= 0 && Vector3.Angle(head.forward, to) < 8f)
            {
                var w = Catalog.TurretGun;
                cooldown = 1f / w.FireRate;
                Vector3 lead = target.Velocity * (to.magnitude / w.Speed) * 0.7f;
                Vector3 dir = (target.Center + lead - muzzle.position).normalized;
                Projectiles.Spawn(owner, muzzle.position, Weapon.Spread(dir, w.Spread), w);
                Fx.Blob(muzzle.position, w.Color, 0.5f, 0.1f, 0.07f);
            }
        }

        Robot FindTarget(Match m)
        {
            Robot best = null;
            float bestD = Catalog.TurretGun.Range;
            foreach (var p in m.Pilots)
            {
                var e = p.Body;
                if (!e || !e.Alive || !m.AreEnemies(owner.Pilot, p)) continue;
                float d = Vector3.Distance(head.position, e.Center);
                if (d >= bestD) continue;
                // Видимость: луч от головы до цели не должен упираться в укрытие
                if (Phys.Raycast(muzzle.position, (e.Center - muzzle.position).normalized, d, null, out var hit) &&
                    hit.collider.GetComponent<Robot>() != e) continue;
                bestD = d;
                best = e;
            }
            return best;
        }
    }
}
