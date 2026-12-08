using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Management;

namespace Part3.Snowball
{
    /// <summary>
    /// Use the desktop simulator without a headset and physical controllers with Quest Link.
    ///
    /// Start with the simulator disabled while XR initializes.
    /// Keep the simulator disabled when a headset is running.
    /// Enable keyboard and mouse simulation when no headset is active.
    /// Keep checking during Play mode so a newly connected headset can take over.
    /// </summary>
    [DefaultExecutionOrder(-30000)]
    public class XRSimulatorAutoToggle : MonoBehaviour
    {
        [Tooltip("Assign the XR Interaction Simulator or XR Device Simulator object in the scene.")]
        public GameObject simulator;

        [Tooltip("Maximum wait for XR initialization before enabling desktop simulation, in seconds.")]
        public float maxWaitSeconds = 15f;

        [Tooltip("Additional frames to allow the display subsystem to start after initialization.")]
        public int settleFrames = 10;

        bool m_Decided;
        bool m_UsingHeadset;

        void Awake()
        {
            // Disable the simulator before its Awake or OnEnable creates simulated devices.
            if (simulator != null) simulator.SetActive(false);
        }

        IEnumerator Start()
        {
            Debug.Log($"[Part3] GPU: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType})");
            if (simulator == null) yield break;

            float waited = 0f;
            var manager = XRGeneralSettings.Instance != null ? XRGeneralSettings.Instance.Manager : null;

            // Wait for XR Plug-in Management initialization to finish, whether successful or not.
            while (manager != null && !manager.isInitializationComplete && waited < maxWaitSeconds)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }

            // Allow several frames for the display subsystem to start running.
            for (int i = 0; i < settleFrames; i++) yield return null;

            // On some devices the display starts later; check again.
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
                Debug.Log("[Part3] No headset detected. Using the keyboard and mouse simulator. " +
                          (manager != null && manager.activeLoader != null
                              ? "(OpenXR loaded. Connecting a headset later will switch to headset input.)"
                              : "(OpenXR did not start. Connect the Quest via Link before entering Play mode.)"));
            }
        }

        void Update()
        {
            // Switch when a headset connects or is worn after entering Play mode.
            if (m_Decided && !m_UsingHeadset && HeadsetRunning())
                UseHeadset();
        }

        void UseHeadset()
        {
            m_UsingHeadset = true;
            if (simulator != null && simulator.activeSelf) simulator.SetActive(false);
            Debug.Log($"[Part3] Headset detected ({XRSettings.loadedDeviceName}). Using headset and controllers. Desktop simulator disabled.");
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
