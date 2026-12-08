using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Part3.Snowball
{
    /// <summary>
    /// 没有头显时测试堆雪人的快捷键：
    ///   F1 叠下一个雪球   F2 放下一个装饰   F3 全部复位
    ///   F4 最上面一节变小 F5 最上面一节变大 F6 把雪人推倒
    ///   F7 戴圣诞帽（换 Santa Tell Me）  F9 戴马戏帽（换 This Is Me）（F8 被这台电脑别的程序占用了）
    /// （也可以按 Enter 扔雪球去砸雪人）
    /// </summary>
    public class DesktopSnowmanTester : MonoBehaviour
    {
        public SnowmanBuilder builder;

        void Update()
        {
            if (builder == null) return;

            if (Pressed(1)) builder.AutoStackNext();
            if (Pressed(2)) builder.AutoDecorateNext();
            if (Pressed(3)) builder.ResetStation();
            if (Pressed(4)) builder.ScaleTop(0.9f);
            if (Pressed(5)) builder.ScaleTop(1.1f);
            if (Pressed(6)) builder.KnockOverFromViewer();
            if (Pressed(7)) builder.TryOnHat("Santa");
            if (Pressed(9)) builder.TryOnHat("Top Hat");
        }

        static bool Pressed(int f)
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
            {
                switch (f)
                {
                    case 1: if (kb.f1Key.wasPressedThisFrame) return true; break;
                    case 2: if (kb.f2Key.wasPressedThisFrame) return true; break;
                    case 3: if (kb.f3Key.wasPressedThisFrame) return true; break;
                    case 4: if (kb.f4Key.wasPressedThisFrame) return true; break;
                    case 5: if (kb.f5Key.wasPressedThisFrame) return true; break;
                    case 6: if (kb.f6Key.wasPressedThisFrame) return true; break;
                    case 7: if (kb.f7Key.wasPressedThisFrame) return true; break;
                    case 9: if (kb.f9Key.wasPressedThisFrame) return true; break;
                }
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.F1 + (f - 1))) return true;
#endif
            return false;
        }
    }
}
