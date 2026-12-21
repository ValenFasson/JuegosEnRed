using UnityEngine;

namespace Shooter.Chat
{
    // Unity runs the filter on the audio thread, on the speaker's GameObject.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AudioSource))]
    public sealed class VoicePlaybackGain : MonoBehaviour
    {
        internal volatile float Gain = 1f;

        private void OnAudioFilterRead(float[] data, int channels)
        {
            float gain = Gain;
            if (gain <= 1f) return;

            for (int i = 0; i < data.Length; i++)
                data[i] *= gain;
        }
    }
}
