using NightPatrol.Player;
using System;
using UnityEngine;
using NightPatrol.Anomalies;

namespace NightPatrol
{
    public class AnomalyAudioManager : MonoBehaviour
    {
        public enum TriggerMode
        {
            Distance,
            DoorOpen
        }

        // ========================================
        // 1. 이상현상별 사운드 설정
        // ========================================

        [Serializable]
        public class AnomalySound
        {
            [Header("이상현상 정보")]
            public string anomalyName;

            public Anomaly anomaly;

            public Transform soundPosition;

            public AudioClip audioClip;

            [Header("재생 조건")]
            public TriggerMode triggerMode = TriggerMode.Distance;

            [Min(0.1f)]
            public float triggerDistance = 3f;

            [Header("강의실 전용")]
            public GameObject classroomAnomalyObject;

            public Door[] targetDoors;

            [Header("사운드 설정")]
            [Range(0f, 1f)]
            public float volume = 0.7f;

            public bool repeatSound = true;

            [Min(0f)]
            public float repeatInterval = 2f;

            [Min(0.1f)]
            public float maxSoundDistance = 10f;

            // 런타임 재생 상태
            [NonSerialized]
            public AudioSource audioSource;

            [NonSerialized]
            public float nextPlayTime;

            [NonSerialized]
            public bool hasPlayed;
        }

        // ========================================
        // 2. Inspector 설정
        // ========================================

        [Header("Player")]
        [SerializeField]
        private Transform player;

        [Header("Anomaly Sounds")]
        [SerializeField]
        private AnomalySound[] anomalySounds;

        // ========================================
        // 3. 초기화
        // ========================================

        private void Awake()
        {
            if (anomalySounds == null)
                return;

            foreach (AnomalySound sound in anomalySounds)
            {
                if (sound == null)
                    continue;

                CreateAudioSource(sound);
            }
        }

        // ========================================
        // 4. AudioSource 자동 생성
        // ========================================

        private void CreateAudioSource(AnomalySound sound)
        {
            if (sound.anomaly == null ||
                sound.audioClip == null)
                return;

            Transform target = sound.soundPosition != null
                ? sound.soundPosition
                : sound.anomaly.transform;

            GameObject audioObject = new GameObject(
                "AnomalyAudio_" + sound.anomalyName
            );

            audioObject.transform.SetParent(target, false);

            AudioSource source =
                audioObject.AddComponent<AudioSource>();

            source.clip = sound.audioClip;
            source.volume = sound.volume;

            source.playOnAwake = false;
            source.loop = false;

            // 3D 공간 사운드
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;

            source.maxDistance =
                Mathf.Max(0.2f, sound.maxSoundDistance);

            source.minDistance =
                Mathf.Min(1f, source.maxDistance * 0.5f);

            sound.audioSource = source;
        }

        // ========================================
        // 5. 이상현상 사운드 상태 확인
        // ========================================

        private void Update()
        {
            if (anomalySounds == null)
                return;

            Transform currentPlayer = player;

            if (currentPlayer == null &&
                PlayerControl.Current != null)
            {
                currentPlayer =
                    PlayerControl.Current.transform;
            }

            foreach (AnomalySound sound in anomalySounds)
            {
                if (sound == null)
                    continue;

                UpdateAnomalySound(sound, currentPlayer);
            }
        }

        private void UpdateAnomalySound(
            AnomalySound sound,
            Transform currentPlayer
        )
        {
            if (sound.audioSource == null)
                return;

            // 이상현상이 발생하지 않았으면 재생 금지
            if (sound.anomaly == null ||
                !sound.anomaly.IsActive ||
                !sound.anomaly.isActiveAndEnabled ||
                !sound.audioSource.isActiveAndEnabled ||
                currentPlayer == null)
            {
                StopSound(sound);
                return;
            }

            bool shouldPlay = false;

            switch (sound.triggerMode)
            {
                case TriggerMode.Distance:

                    shouldPlay =
                        IsPlayerNear(sound, currentPlayer);

                    break;

                case TriggerMode.DoorOpen:

                    shouldPlay =
                        IsClassroomDoorOpen(sound);

                    break;
            }

            if (shouldPlay)
            {
                PlaySound(sound);
            }
            else
            {
                StopSound(sound);
            }
        }

        // ========================================
        // 6. 일반 이상현상 - 거리 확인
        // ========================================

        private bool IsPlayerNear(
            AnomalySound sound,
            Transform currentPlayer
        )
        {
            Vector3 targetPosition =
                sound.audioSource.transform.position;

            float distance = Vector3.Distance(
                currentPlayer.position,
                targetPosition
            );

            return distance <= sound.triggerDistance;
        }

        // ========================================
        // 7. 강의실 이상현상 - 문 열림 확인
        // ========================================

        private bool IsClassroomDoorOpen(
            AnomalySound sound
        )
        {
            ClassroomAnomalyController classroom =
                sound.anomaly as ClassroomAnomalyController;

            if (classroom == null ||
                sound.classroomAnomalyObject == null)
                return false;

            // 현재 발생한 강의실 이상현상이
            // 지정한 우주 또는 생일 이상현상인지 확인
            if (classroom.ActiveClassroomAnomaly !=
                sound.classroomAnomalyObject)
                return false;

            if (sound.targetDoors == null)
                return false;

            // 연결된 문 중 하나라도 열리면 재생
            foreach (Door door in sound.targetDoors)
            {
                if (door != null && door.IsOpen)
                    return true;
            }

            return false;
        }

        // ========================================
        // 8. 사운드 재생 및 반복 재생
        // ========================================

        private void PlaySound(AnomalySound sound)
        {
            if (sound.audioSource == null)
                return;

            // 재생 중인 음원이 있으면 중복 재생 방지
            if (sound.audioSource.isPlaying)
                return;

            // 반복 재생을 사용하지 않는 경우
            if (!sound.repeatSound && sound.hasPlayed)
                return;

            // 반복 재생 대기 시간
            if (Time.time < sound.nextPlayTime)
                return;

            sound.audioSource.volume = sound.volume;
            sound.audioSource.Play();

            sound.hasPlayed = true;

            sound.nextPlayTime =
                Time.time +
                sound.audioClip.length +
                sound.repeatInterval;
        }

        // ========================================
        // 9. 사운드 중지
        // ========================================

        private void StopSound(AnomalySound sound)
        {
            if (sound.audioSource != null &&
                sound.audioSource.isPlaying)
            {
                sound.audioSource.Stop();
            }

            sound.hasPlayed = false;
            sound.nextPlayTime = 0f;
        }

        // ========================================
        // 10. 전체 사운드 중지
        // ========================================

        public void StopAllSounds()
        {
            if (anomalySounds == null)
                return;

            foreach (AnomalySound sound in anomalySounds)
            {
                if (sound != null)
                    StopSound(sound);
            }
        }

        private void OnDisable()
        {
            StopAllSounds();
        }

        private void OnDestroy()
        {
            if (anomalySounds == null)
                return;

            foreach (AnomalySound sound in anomalySounds)
            {
                if (sound != null &&
                    sound.audioSource != null)
                {
                    Destroy(sound.audioSource.gameObject);
                }
            }
        }
    }
}
