using System.IO;
using UnityEditor;
using UnityEngine;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 第七批：三种钥匙（开发计划 V1.4 3.2；模型 Tools~/item_build_r6.py，用户 2026-12-01 看图后说“可以定”，
    /// 同一天又说普通钥匙不要木牌、只有特殊钥匙带）。在物品目录里（ItemArtSetup.Models）。
    /// 闪光不在这里：用户让「游戏内置地图」会话做（金属高光一闪，不要星芒贴片；Assets/_Art/Scripts/KeyGlint.cs），
    /// 这边先做过的一版星芒（KeyGlintVisual）没给用户看过，已经撤掉。
    /// 批处理：KeysBuildAndCheck = SetupAll 之后出检查图（Logs/keycheck）。
    /// </summary>
    internal static partial class ItemArtSetup
    {
        internal const string BoxKeyModel = "Item_BoxKey", RoomKeyModel = "Item_RoomKey", GardenKeyModel = "Item_GardenKey";

        /// <summary>检查图：三把钥匙放在深色台面上，暗处和亮处各一张。</summary>
        public static void KeysCheck()
        {
            const string dir = "Logs/keycheck";
            Directory.CreateDirectory(dir);
            foreach (var f in Directory.GetFiles(dir, "*.png")) File.Delete(f);
            var (cam, key) = ExplorerSetup.Stage();
            var table = GameObject.CreatePrimitive(PrimitiveType.Cube);
            table.transform.position = new Vector3(0f, .35f, 0f);
            table.transform.localScale = new Vector3(1.2f, .7f, .6f);
            var wood = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            wood.SetColor("_BaseColor", new Color(.10f, .065f, .04f));
            wood.SetFloat("_Smoothness", .35f);
            table.GetComponent<Renderer>().sharedMaterial = wood;
            string[] models = { BoxKeyModel, RoomKeyModel, GardenKeyModel };
            for (int i = 0; i < models.Length; i++)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/{models[i]}.prefab");
                if (prefab == null) { Debug.LogError("[Hako Keys] 没有预制体 " + models[i] + "（先跑 SetupAll）"); return; }
                var t = ((GameObject)PrefabUtility.InstantiatePrefab(prefab)).transform;
                t.SetPositionAndRotation(new Vector3((i - 1) * .32f, .70f, 0f), Quaternion.Euler(0f, 70f + i * 25f, 0f));
            }
            var near = new Vector3(0f, 1.15f, -.55f);
            var rot = Quaternion.LookRotation(new Vector3(0f, .70f, 0f) - near);
            cam.fieldOfView = 45f;
            for (int pass = 0; pass < 2; pass++) ExplorerSetup.Shoot(cam, key, near, rot, $"{dir}/keys_lit.png", 960, 540);
            key.intensity = .25f;
            RenderSettings.ambientLight = new Color(.10f, .10f, .12f);
            for (int pass = 0; pass < 2; pass++) ExplorerSetup.Shoot(cam, key, near, rot, $"{dir}/keys_dark.png", 960, 540);
            Debug.Log("[Hako Keys] 检查图在 " + dir);
        }

        /// <summary>批处理：目录（含钥匙）→ 钥匙的检查图。</summary>
        public static void KeysBuildAndCheck()
        {
            SetupAll();
            KeysCheck();
        }
    }
}
