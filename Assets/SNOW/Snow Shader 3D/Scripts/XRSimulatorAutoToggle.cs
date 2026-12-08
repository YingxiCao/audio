using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Management;

namespace Part3.Snowball
{
    /// <summary>
    /// 没戴头显时用键盘鼠标模拟器测试；接上头显（Quest Link）时不开模拟器，避免两套输入打架。
    ///
    /// 做法：场景一开始先把模拟器关掉（最早执行），等 XR 初始化结束后再判断：
    ///   · 有头显在跑 → 模拟器保持关闭，用真头显和手柄
    ///   · 没有头显   → 再打开模拟器，用键盘鼠标
    /// 之后一直留意：如果 Play 以后头显才连上 / 才戴上，也会自动关掉模拟器。
    /// </summary>
    [DefaultExecutionOrder(-30000)]
    public class XRSimulatorAutoToggle : MonoBehaviour
    {
        [Tooltip("场景里的 XR Interaction Simulator / XR Device Simulator 物体")]
        public GameObject simulator;

        [Tooltip("最多等 XR 初始化多少秒，超时就先用键盘鼠标模拟器")]
        public float maxWaitSeconds = 15f;

        [Tooltip("XR 初始化完成后，再给显示子系统几帧时间启动")]
        public int settleFrames = 10;

        bool m_Decided;
        bool m_UsingHeadset;

        void Awake()
        {
            // 在模拟器自己的 Awake / OnEnable 之前关掉它，免得它先创建模拟设备
            if (simulator != null) simulator.SetActive(false);
        }

        IEnumerator Start()
        {
            Debug.Log($"[Part3] 显卡：{SystemInfo.graphicsDeviceName}（{SystemInfo.graphicsDeviceType}）");
            if (simulator == null) yield break;

            float waited = 0f;
            var manager = XRGeneralSettings.Instance != null ? XRGeneralSettings.Instance.Manager : null;

            // 等 XR Plug-in Management 初始化结束（成功或失败都算结束）
            while (manager != null && !manager.isInitializationComplete && waited < maxWaitSeconds)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }

            // 初始化完成后显示子系统还需要几帧才会 running
            for (int i = 0; i < settleFrames; i++) yield return null;

            // 有加载器但显示还没跑起来时，再多等一会儿
            while (!HeadsetRunning() && manager != null && manager.activeLoader != null && waited < maxWaitSeconds)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }

            m_Decided = true;
            if (HeadsetRunning())
            {
                UseHeadset();
            }
            else
            {
                simulator.SetActive(true);
                Debug.Log("[Part3] 没有检测到头显，使用键盘鼠标模拟器。" +
                          (manager != null && manager.activeLoader != null
                              ? "（OpenXR 已加载，如果之后戴上头显，会自动切换到头显）"
                              : "（OpenXR 没有启动：请确认 Quest 已经连上 Link 后再按 Play）"));
            }
        }

        void Update()
        {
            // Play 之后头显才连上 / 才戴上：自动切换到头显
            if (m_Decided && !m_UsingHeadset && HeadsetRunning())
                UseHeadset();
        }

        void UseHeadset()
        {
            m_UsingHeadset = true;
            if (simulator != null && simulator.activeSelf) simulator.SetActive(false);
            Debug.Log($"[Part3] 检测到头显（{XRSettings.loadedDeviceName}），使用真头显和手柄，键盘鼠标模拟器已关闭。");
        }

        static readonly List<XRDisplaySubsystem> s_Displays = new List<XRDisplaySubsystem>();

        static bool HeadsetRunning()
        {
            if (XRSettings.isDeviceActive) return true;
            SubsystemManager.GetSubsystems(s_Displays);
            foreach (var d in s_Displays)
                if (d != null && d.running) return true;
            return false;
        }
    }
}
