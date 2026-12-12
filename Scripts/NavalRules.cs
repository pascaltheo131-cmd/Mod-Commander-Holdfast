using System.Collections.Generic;
using UnityEngine;

namespace HoldfastCommander
{
    // Trajectoire d'un canon de navire, calculée comme le jeu.
    public class NavalGun
    {
        public readonly float MaxUp; // hausse maximale de la pièce (°)
        private const float MinUp = -5f;
        private readonly float _speed, _gravity, _cutAt, _cutSpeed, _cutGravity;

        // Après cutAt m parcourus, le jeu multiplie vitesse et gravité par cutSpeed et cutGravity.
        public NavalGun(float speed, float gravity, float cutAt, float cutSpeed, float cutGravity, float maxUp)
        {
            _speed = speed; _gravity = gravity; _cutAt = cutAt; _cutSpeed = cutSpeed; _cutGravity = cutGravity; MaxUp = maxUp;
        }

        // Distance (m) où le boulet tiré avec upDeg de hausse est descendu de height m.
        public float Reach(float upDeg, float height) =>
            Fly(_speed, _gravity, upDeg * Mathf.Deg2Rad, 0f, height, true);

        // Hausse (°) pour toucher à distance m ; la hausse maximale si c'est trop loin.
        public float UpFor(float distance, float height)
        {
            float low = MinUp, high = MaxUp;
            for (var i = 0; i < 12; i++)
            {
                var mid = (low + high) / 2f;
                if (Reach(mid, height) < distance) low = mid; else high = mid;
            }
            return high;
        }

        // SimulateStaticProjectilePath : pas de 0,1 s, 100 au plus ; la hauteur suit la formule du jeu, pas la parabole exacte.
        private float Fly(float speed, float gravity, float up, float x0, float y0, bool cut)
        {
            float vx = speed * Mathf.Cos(up), vy = speed * Mathf.Sin(up) - gravity * 0.1f;
            float px = x0, py = y0, flown = 0f;
            for (var i = 1; i < 100; i++)
            {
                vy -= gravity * 0.1f;
                float x = x0 + vx * i * 0.1f, y = y0 + vy * i * 0.1f;
                if (y <= 0f) return py > y ? px + (x - px) * py / (py - y) : px;
                flown += Mathf.Sqrt((x - px) * (x - px) + (y - py) * (y - py));
                if (cut && flown >= _cutAt) return Fly(speed * _cutSpeed, gravity * _cutGravity, Mathf.Atan2(y - py, x - px), x, y, false);
                px = x;
                py = y;
            }
            return px;
        }
    }

    // Règles navales pures : aucune dépendance au jeu, testées hors du jeu.
    public static class NavalRules
    {
        // Cible dans l'arc de tir horizontal (y ignoré) et à portée du canon.
        public static bool InArc(Vector3 muzzle, Vector3 axis, Vector3 target, float arcDeg, float range)
        {
            float tx = target.x - muzzle.x, tz = target.z - muzzle.z;
            float dist = Mathf.Sqrt(tx * tx + tz * tz);
            float axisLen = Mathf.Sqrt(axis.x * axis.x + axis.z * axis.z);
            if (dist <= 0f || axisLen <= 0f || dist > range) return false;
            float dot = axis.x * tx + axis.z * tz;
            float cross = axis.x * tz - axis.z * tx;
            return Mathf.Abs(Mathf.Atan2(cross, dot)) * Mathf.Rad2Deg <= arcDeg;
        }

        // Index de la cible la plus proche (horizontal) dans l'arc et à portée, -1 sinon.
        public static int NearestInArc(Vector3 muzzle, Vector3 axis, float arcDeg, float range, IList<Vector3> targets)
        {
            int best = -1;
            float bestSqr = float.MaxValue;
            for (int i = 0; i < targets.Count; i++)
            {
                if (!InArc(muzzle, axis, targets[i], arcDeg, range)) continue;
                float d = Flat2(muzzle, targets[i]);
                if (d < bestSqr) { bestSqr = d; best = i; }
            }
            return best;
        }

        // Angles de visée d'une direction exprimée dans le repère du canon (z = axe de la pièce) : direction (> 0 à droite)
        // et hausse (> 0 vers le haut), en degrés. Le jeu les prend en absolu (CannonAimer.SetRotation, z84).
        public static void AimAngles(Vector3 localDir, out float yawDeg, out float pitchUpDeg)
        {
            float flat = Mathf.Sqrt(localDir.x * localDir.x + localDir.z * localDir.z);
            yawDeg = Mathf.Atan2(localDir.x, localDir.z) * Mathf.Rad2Deg;
            pitchUpDeg = Mathf.Atan2(localDir.y, flat) * Mathf.Rad2Deg;
        }

        // Valeurs du jeu (CannonInfo « Ship - … », boulets et CannonAimer lus dans ses données le 12/12/2026), par nom de pièce ; null si inconnue.
        // shortcut: recopiées à la main ; à relire si une mise à jour de Holdfast change la portée des canons.
        public static NavalGun Gun(string name)
        {
            if (name.StartsWith("Cannon_4Pdr")) return new NavalGun(100f, 5f, 225f, 1f, 4f, 10f);
            if (name.StartsWith("Cannon_9Pdr")) return new NavalGun(190f, 12f, 300f, 1f, 4f, 10f);
            if (name.StartsWith("Cannon_18Pdr")) return new NavalGun(190f, 12f, 300f, 1f, 4f, 11f);
            if (name.StartsWith("Cannon_24Pdr")) return new NavalGun(400f, 40f, 300f, 0.6f, 1.75f, 10f);
            return null;
        }

        // Dispersion (°) : spreadDeg, plus un quart de spreadDeg par palier de 100 m atteint (z124).
        public static float Spread(float distance, float spreadDeg)
        {
            return spreadDeg * (1f + 0.25f * Mathf.Floor(distance / 100f));
        }

        // Pièce inconnue de Gun : hausse linéaire, degPer100 degrés par 100 m, entre 0 et maxDeg.
        public static float Elevation(float distance, float degPer100, float maxDeg)
        {
            return Mathf.Clamp(distance * degPer100 / 100f, 0f, maxDeg);
        }

        // Correction de hausse (degrés, négative) d'un canon placé height m plus haut que la batterie de réglage, à distance m.
        public static float HeightCorrection(float height, float distance)
        {
            return distance < 1f ? 0f : -Mathf.Atan2(height, distance) * Mathf.Rad2Deg;
        }

        // Ennemis : factions différentes et aucune "None" (0).
        public static bool IsEnemy(int ownFaction, int otherFaction)
        {
            return ownFaction != 0 && otherFaction != 0 && ownFaction != otherFaction;
        }

        // Index du navire le plus proche à radius m (horizontal), -1 sinon.
        public static int ShipUnder(Vector3 pos, IList<Vector3> shipPositions, float radius)
        {
            int best = -1;
            float bestSqr = radius * radius;
            for (int i = 0; i < shipPositions.Count; i++)
            {
                float dx = shipPositions[i].x - pos.x, dz = shipPositions[i].z - pos.z;
                float sqr = dx * dx + dz * dz;
                if (sqr <= bestSqr) { bestSqr = sqr; best = i; }
            }
            return best;
        }

        // Tir dégagé : un ennemi dans l'arc et aucun navire allié dans l'arc plus près que l'ennemi le plus proche.
        public static bool ClearShot(Vector3 muzzle, Vector3 axis, float arcDeg, float range, IList<Vector3> enemies, IList<Vector3> allies)
        {
            float best = float.MaxValue;
            foreach (var e in enemies)
                if (InArc(muzzle, axis, e, arcDeg, range)) best = Mathf.Min(best, Flat2(muzzle, e));
            if (best == float.MaxValue) return false;
            foreach (var a in allies)
                if (InArc(muzzle, axis, a, arcDeg, range) && Flat2(muzzle, a) < best) return false;
            return true;
        }

        private static float Flat2(Vector3 a, Vector3 b) { float x = a.x - b.x, z = a.z - b.z; return x * x + z * z; }

        // Ordres du menu capitaine traités par le mod naval (les autres que 20, 29, 30 sont sans effet en V1).
        public static bool IsCaptainOrder(int order)
        {
            return order == 19 || order == 20 || order == 21 || order == 22 || order == 23 || order == 25 || order == 29 || order == 30;
        }

        // Un canon tire s'il est prêt, sans humain, avec un ennemi dans l'arc, et désigné : tous ensemble en bordée, par petits groupes à volonté (z114).
        public static bool WantsFire(FireMode mode, bool chosen, bool ready, bool human, bool enemyInArc)
        {
            return ready && !human && enemyInArc && chosen && mode != FireMode.Hold;
        }

        // Changement de bord : un canonnier assis sur un canon interdit passe sur un canon permis et libre.
        // allowed[i] : canon i du bord choisi ; manned[i] : canon i servi. Rend (depuis, vers) ou (-1, -1).
        public static void Reassign(IList<bool> allowed, IList<bool> manned, out int from, out int to)
        {
            from = -1; to = -1;
            for (var i = 0; i < allowed.Count && to < 0; i++) if (allowed[i] && !manned[i]) to = i;
            if (to < 0) return;
            for (var i = 0; i < allowed.Count; i++) if (!allowed[i] && manned[i]) { from = i; return; }
            to = -1;
        }

        // Camp qui reçoit le prochain navire : celui qui en a le moins (égalité : le premier).
        public static int FleetFaction(int a, int countA, int b, int countB) => countB < countA ? b : a;

        // Bord choisi par le capitaine (ShipSide du jeu : 0 aucun = les deux, 1 gauche, 2 droite) ; dotRight = axe du canon · droite du navire.
        // instanceID d'un tableau de références Unity dans un JsonUtility.ToJson (« "nom":[{"instanceID":12},...] »), dans l'ordre,
        // entrées vides (0) comprises pour garder les index. null si le tableau est absent.
        public static List<int> InstanceIds(string json, string field)
        {
            var key = "\"" + field + "\":[";
            var i = json.IndexOf(key);
            if (i < 0) return null;
            i += key.Length;
            var end = json.IndexOf(']', i);
            if (end < 0) return null;
            var ids = new List<int>();
            foreach (var part in json.Substring(i, end - i).Split('}'))
            {
                var c = part.IndexOf("instanceID\":");
                if (c < 0) continue;
                int id;
                ids.Add(int.TryParse(part.Substring(c + 12).Trim(), out id) ? id : 0);
            }
            return ids;
        }

        /// <summary>Référence d'objet d'un champ simple (JsonUtility : "champ":{"instanceID":N}) ; 0 si absent.</summary>
        public static int InstanceId(string json, string field)
        {
            var key = "\"" + field + "\":{\"instanceID\":";
            var i = json.IndexOf(key);
            if (i < 0) return 0;
            i += key.Length;
            var end = i;
            while (end < json.Length && (json[end] == '-' || char.IsDigit(json[end]))) end++;
            int id;
            return int.TryParse(json.Substring(i, end - i), out id) ? id : 0;
        }

        // Bord regardé par le capitaine (jeu : SignedAngle(avant navire, caméra) >= 0 → gauche) ; dotRight = caméra · droite du navire.
        public static int LookSide(float dotRight) => dotRight > 0f ? 2 : 1;

        public static bool SideAllows(int side, float dotRight)
        {
            return side == 1 ? dotRight < 0f : side == 2 ? dotRight > 0f : true;
        }

        // Poste de frappe : à gap m du point touché de la pièce, côté centre du navire, à hauteur du pont ; yaw face au point (z87).
        public static Vector3 RepairStand(Vector3 contact, Vector3 centre, float deckY, float gap, out float yaw)
        {
            var toCentre = new Vector3(centre.x - contact.x, 0f, centre.z - contact.z);
            var len = Mathf.Sqrt(toCentre.x * toCentre.x + toCentre.z * toCentre.z);
            toCentre = len > 0.01f ? toCentre * (1f / len) : Vector3.zero;
            yaw = Mathf.Atan2(-toCentre.x, -toCentre.z) * Mathf.Rad2Deg;
            var stand = contact + toCentre * gap;
            stand.y = deckY;
            return stand;
        }

        // Durée de frappe : 1 s par 10 PV perdus, au plus 30 s (spec z79 (d)).
        public static float StrikeSeconds(int hpLost)
        {
            return Mathf.Clamp(hpLost / 10f, 0f, 30f);
        }

        // Équipage = canonniers + réparateurs + capitaine.
        public static int CrewSize(int cannons, int repairers)
        {
            return cannons + repairers + 1;
        }

        public static bool RespawnDue(float diedAt, float now, float delay)
        {
            return now - diedAt >= delay;
        }

        // Rôle qui manque à l'équipage (canonniers d'abord, puis réparateurs, puis le musicien) ; faux s'il est complet.
        public static bool TryMissing(int gunners, int repairers, int musicians, int wantGunners, int wantRepairers, out NavalRole role)
        {
            role = gunners < wantGunners ? NavalRole.Gunner : repairers < wantRepairers ? NavalRole.Repairer : NavalRole.Musician;
            return gunners < wantGunners || repairers < wantRepairers || musicians < 1;
        }
    }

    // Ordres du capitaine : Hold = cessez-le-feu, Volley = un tir par canon prêt (puis Hold), AtWill = feu à volonté.
    public enum FireMode { Hold, Volley, AtWill }

    // Rôle d'un bot d'équipage naval (Bot.NavalRole, lu seulement pour une ligne IsNaval).
    public enum NavalRole { Gunner, Repairer, Musician }
}
