using UnityEngine;

namespace MorskoyBoy
{
    /// <summary>
    /// Линкор флота: одна модель на весь флот, башни — отдельные вращающиеся объекты
    /// (требования из раздела 8 GDD). Берётся модель Richelieu из Resources; если её нет —
    /// заглушка из примитивов с теми же точками: BridgeAnchor, AimPoint и три башни с Muzzle.
    /// Начало координат — центр корабля на ватерлинии, +Z — нос.
    /// </summary>
    public static class ShipBuilder
    {
        public static readonly string[] Names = { "Гангут", "Полтава", "Севастополь", "Петропавловск" };

        static Material hullMat, deckMat, darkMat;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { hullMat = null; deckMat = null; darkMat = null; }

        static void EnsureMaterials()
        {
            if (hullMat != null) return;
            hullMat = Vfx.Lit(new Color(0.36f, 0.39f, 0.43f), 0.25f);
            deckMat = Vfx.Lit(new Color(0.27f, 0.29f, 0.32f), 0.15f);
            darkMat = Vfx.Lit(new Color(0.12f, 0.13f, 0.15f), 0.3f);
        }

        static GameObject Box(string name, Transform parent, Vector3 pos, Vector3 size, Material mat)
        {
            return Vfx.Prim(PrimitiveType.Cube, name, parent, pos, size, mat, true);
        }

        static GameObject Cyl(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            return Vfx.Prim(PrimitiveType.Cylinder, name, parent, pos, scale, mat, true);
        }

        /// <summary>
        /// Модель линкора (Richelieu), собранная в редакторе: «Морской бой → Собрать модель линкора».
        /// В префабе есть BridgeAnchor, AimPoint, BridgeShell и TurretA/B/C с Barrels/Muzzle.
        /// </summary>
        const string ModelResource = "Ships/Richelieu";
        static readonly string[] ModelTurrets = { "TurretA", "TurretB", "TurretC" };

        public static Ship Build(string shipName)
        {
            var model = Resources.Load<GameObject>(ModelResource);
            return model != null ? BuildFromModel(shipName, model) : BuildPrimitive(shipName);
        }

        static Ship BuildFromModel(string shipName, GameObject model)
        {
            var rootGo = new GameObject("Ship " + shipName);
            Transform root = rootGo.transform;
            if (World.Root != null) root.SetParent(World.Root, false);

            var inst = Object.Instantiate(model, root, false);
            inst.name = model.name;
            Transform m = inst.transform;

            var turrets = new Turret[ModelTurrets.Length];
            for (int i = 0; i < ModelTurrets.Length; i++)
            {
                Transform t = m.Find(ModelTurrets[i]);
                Transform barrels = t.Find("Barrels");
                // Башня может стоять в модели развёрнутой к корме — её ось и есть центр сектора.
                float centerYaw = Mathf.DeltaAngle(0f, t.localEulerAngles.y);
                var turret = t.gameObject.AddComponent<Turret>();
                turret.Setup(root, centerYaw, barrels, barrels.Find("Muzzle"));
                turrets[i] = turret;
            }

            var motor = rootGo.AddComponent<ShipMotor>();
            var battery = rootGo.AddComponent<MainBattery>();
            var ai = rootGo.AddComponent<AllyAI>();
            var ship = rootGo.AddComponent<Ship>();
            battery.Setup(ship, turrets);
            ship.Setup(shipName, motor, battery, ai, m.Find("BridgeAnchor"), m.Find("AimPoint"), m.Find("BridgeShell").gameObject);
            ai.Setup(ship);
            return ship;
        }

        static Ship BuildPrimitive(string shipName)
        {
            EnsureMaterials();
            var rootGo = new GameObject("Ship " + shipName);
            Transform root = rootGo.transform;
            if (World.Root != null) root.SetParent(World.Root, false);

            // Корпус: осадка 3 м, борт 6 м, длина около 160 м.
            Box("Hull", root, new Vector3(0f, 1.5f, -5f), new Vector3(22f, 9f, 150f), hullMat);
            var bow = Box("Bow", root, new Vector3(0f, 1.5f, 70f), new Vector3(15.5f, 9f, 15.5f), hullMat);
            bow.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);

            // Надстройка и башня мостика.
            Box("Superstructure", root, new Vector3(0f, 10.5f, 5f), new Vector3(14f, 9f, 30f), deckMat);
            Box("Tower", root, new Vector3(0f, 18f, 8f), new Vector3(9f, 6f, 12f), hullMat);
            Cyl("Funnel1", root, new Vector3(0f, 20f, -4f), new Vector3(5f, 5f, 5f), darkMat);
            Cyl("Funnel2", root, new Vector3(0f, 13f, -24f), new Vector3(5f, 7f, 5f), darkMat);
            Cyl("Mast", root, new Vector3(0f, 29f, 0f), new Vector3(0.8f, 8f, 0.8f), darkMat);
            Box("Barbette", root, new Vector3(0f, 7.75f, 36f), new Vector3(9f, 3.5f, 9f), deckMat);

            // Мостик: у корабля игрока сюда ставится интерьер (Bridge), у союзников — коробка-заглушка.
            var anchor = new GameObject("BridgeAnchor").transform;
            anchor.SetParent(root, false);
            anchor.localPosition = new Vector3(0f, 21f, 9.5f);
            var shell = Box("BridgeShell", root, new Vector3(0f, 22.5f, 9.7f), new Vector3(7.4f, 3f, 6.4f), deckMat);

            var aim = new GameObject("AimPoint").transform;
            aim.SetParent(root, false);
            aim.localPosition = new Vector3(0f, 8f, 0f);

            // Главный калибр: две башни в носу, одна в корме.
            var turrets = new[]
            {
                MakeTurret(root, "TurretA", new Vector3(0f, 6f, 52f), 0f),
                MakeTurret(root, "TurretB", new Vector3(0f, 9.5f, 36f), 0f),
                MakeTurret(root, "TurretC", new Vector3(0f, 6f, -45f), 180f)
            };

            var motor = rootGo.AddComponent<ShipMotor>();
            var battery = rootGo.AddComponent<MainBattery>();
            var ai = rootGo.AddComponent<AllyAI>();
            var ship = rootGo.AddComponent<Ship>();
            battery.Setup(ship, turrets);
            ship.Setup(shipName, motor, battery, ai, anchor, aim, shell);
            ai.Setup(ship);
            return ship;
        }

        static Turret MakeTurret(Transform root, string name, Vector3 pos, float centerYaw)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, centerYaw, 0f);
            Box("House", go.transform, new Vector3(0f, 1.75f, 0f), new Vector3(10f, 3.5f, 11f), hullMat);

            var barrels = new GameObject("Barrels").transform;
            barrels.SetParent(go.transform, false);
            barrels.localPosition = new Vector3(0f, 2.2f, 5.5f);
            for (int i = -1; i <= 1; i++)
            {
                var b = Vfx.Prim(PrimitiveType.Cylinder, "Barrel", barrels, new Vector3(i * 2.7f, 0f, 7f), new Vector3(0.9f, 7f, 0.9f), darkMat);
                b.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            }

            var muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(barrels, false);
            muzzle.localPosition = new Vector3(0f, 0f, 15f);

            var turret = go.AddComponent<Turret>();
            turret.Setup(root, centerYaw, barrels, muzzle);
            return turret;
        }
    }
}
