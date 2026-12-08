using System.Collections;
using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public sealed class SeasonalAmbience : MonoBehaviour
{
    public AudioSource[] streamReaches;
    static AudioSource outgoing;
    AudioSource bed;
    float sceneVolume;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetTransition() => outgoing = null;

    void Awake()
    {
        bed = GetComponent<AudioSource>();
        sceneVolume = bed.volume;
        if (outgoing) bed.volume = 0;
    }

    IEnumerator Start()
    {
        // Adjacent river emitters use distinct passages of the same stream recording.
        for (int i = 0; i < streamReaches.Length; i++)
        {
            var reach = streamReaches[i];
            if (reach && reach.clip)
                reach.timeSamples = (int)(reach.clip.samples * ((i + 0.5f) / streamReaches.Length));
        }
        if (!outgoing) yield break;
        var previous = outgoing;
        float original = previous.volume;
        const float duration = 1.6f;
        for (float elapsed = 0; elapsed < duration; elapsed += Time.unscaledDeltaTime)
        {
            float angle = Mathf.Clamp01(elapsed / duration) * Mathf.PI * .5f;
            bed.volume = sceneVolume * Mathf.Sin(angle);
            if (previous) previous.volume = original * Mathf.Cos(angle);
            yield return null;
        }
        bed.volume = sceneVolume;
        if (previous) Destroy(previous.gameObject);
        outgoing = null;
    }

    public void CarryIntoNextSeason()
    {
        if (outgoing && outgoing != bed) Destroy(outgoing.gameObject);
        outgoing = bed;
        transform.SetParent(null, true);
        DontDestroyOnLoad(gameObject);
    }
}
