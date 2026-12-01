using System.Collections.Generic;
using UnityEngine;

namespace HakoOnna.Art
{
    /// <summary>
    /// 门外停着的车：探索者们开来的那辆 1990 年代末的旅行车（UI 提案 3.1 / 8.5；模型 Grab3D “1990s Station Wagon”，CC0）。
    /// 美术负责，纯表现，不同步。场景里在 House_Blockout/Dressing/Outskirts/Outskirts_Car：院外风景的一部分，
    /// 没有碰撞体、不投影（和院外别的东西一样，月光的影子不进院子）。
    /// <list type="bullet">
    /// <item><c>SetLights(true)</c>：前大灯、尾灯亮，两盏聚光灯（车灯）往前照。主菜单和大厅用（MenuStage）。</item>
    /// <item><c>SetLights(false)</c>：全黑。场景里默认就是这样，对局里一直黑着【建议】（UI 提案 8.3 第 2 问：大门关上时车灯一起灭，
    ///   守住美术设定 3.5 的“不做亮着的灯”）。</item>
    /// </list>
    /// 找车：<see cref="Find"/>（场景里没有车返回 null）。<see cref="Beams"/> 是两盏车灯，程序要调亮度可以直接改。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CarVisual : MonoBehaviour
    {
        [Tooltip("车身（材质槽：车漆、前大灯、尾灯）")] [SerializeField] Renderer body;
        [SerializeField] int headSlot = 1, tailSlot = 2;
        [SerializeField] Material headOff, headOn, tailOff, tailOn;
        [Tooltip("两盏车灯（聚光灯），灭着时关掉")] [SerializeField] Light[] beams = new Light[0];

        static CarVisual current;
        bool lit;

        /// <summary>场景里的那辆车；没有返回 null。</summary>
        public static CarVisual Find()
        {
            if (current == null) current = FindFirstObjectByType<CarVisual>();
            return current;
        }

        public bool LightsOn => lit;
        public IReadOnlyList<Light> Beams => beams;

        void OnEnable() => current = this;

        void OnDisable()
        {
            if (current == this) current = null;
        }

        /// <summary>车灯开 / 关（马上，没有过渡）。</summary>
        public void SetLights(bool on)
        {
            lit = on;
            if (body != null)
            {
                var mats = body.sharedMaterials;
                if (headSlot >= 0 && headSlot < mats.Length) mats[headSlot] = on ? headOn : headOff;
                if (tailSlot >= 0 && tailSlot < mats.Length) mats[tailSlot] = on ? tailOn : tailOff;
                body.sharedMaterials = mats;
            }
            foreach (var beam in beams)
                if (beam != null) beam.enabled = on;
        }

#if UNITY_EDITOR
        /// <summary>CarSetup 搭预制体时填进来。</summary>
        public void EditorSetup(Renderer bodyRenderer, int head, int tail, Material headDark, Material headLit,
            Material tailDark, Material tailLit, Light[] lamps)
        {
            body = bodyRenderer;
            headSlot = head;
            tailSlot = tail;
            headOff = headDark;
            headOn = headLit;
            tailOff = tailDark;
            tailOn = tailLit;
            beams = lamps;
        }
#endif
    }
}
