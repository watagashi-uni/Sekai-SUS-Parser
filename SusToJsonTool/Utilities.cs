using Sekai.Live;
using UnityEngine;

namespace Sekai
{
    public static class LiveUtility
    {
        public static readonly Vector2 Vector2Zero = new Vector2(0f, 0f);

        public static float GetLaneOffset(NoteCategory category, LiveBundleBuildData bundleBuildData)
        {
            if (bundleBuildData == null)
            {
                return 0f;
            }
            return category switch
            {
                NoteCategory.Flick or NoteCategory.FrictionFlick => bundleBuildData.FlickNoteOffsetX,
                NoteCategory.Long or NoteCategory.FrictionLong or NoteCategory.FrictionHideLong => bundleBuildData.LongNoteOffsetX,
                _ => bundleBuildData.NormalNoteOffsetX
            };
        }

        public static float ScreenDpiToInch(float value)
        {
            return value;
        }

        public static JudgeFrameType GetINoteToJudgeFrameType(INote note)
        {
            bool isCritical = note?.Type == NoteType.Critical;
            bool hasParent = note?.ParentNote != null;
            return note?.Category switch
            {
                NoteCategory.Long => hasParent
                    ? (isCritical ? JudgeFrameType.Long_End_Critical : JudgeFrameType.Long_End)
                    : (isCritical ? JudgeFrameType.Long_Critical : JudgeFrameType.Long),
                NoteCategory.Flick => hasParent
                    ? (isCritical ? JudgeFrameType.Long_End_Flick_Critical : JudgeFrameType.Long_End_Flick)
                    : (isCritical ? JudgeFrameType.Flick_Critical : JudgeFrameType.Flick),
                NoteCategory.Friction or NoteCategory.FrictionHide => hasParent
                    ? (isCritical ? JudgeFrameType.Friction_Long_End_Critical : JudgeFrameType.Friction_Long_End)
                    : (isCritical ? JudgeFrameType.Friction_Critical : JudgeFrameType.Friction),
                NoteCategory.FrictionLong or NoteCategory.FrictionHideLong => hasParent
                    ? (isCritical ? JudgeFrameType.Friction_Long_End_Critical : JudgeFrameType.Friction_Long_End)
                    : (isCritical ? JudgeFrameType.Friction_Long_Critical : JudgeFrameType.Friction_Long),
                NoteCategory.FrictionFlick => hasParent
                    ? (isCritical ? JudgeFrameType.Long_End_Flick_Critical : JudgeFrameType.Long_End_Flick)
                    : (isCritical ? JudgeFrameType.Friction_Flick_Critical : JudgeFrameType.Friction_Flick),
                _ => isCritical ? JudgeFrameType.Normal_Critical : JudgeFrameType.Normal
            };
        }

        public static bool IsJudgmentTiming(JudgeFrameType frameType, float offsetJudgeTime)
        {
            if (!LiveConfig.noteTypeJudgeData.JudgeTimes.TryGetValue(frameType, out JudgeTimeData judgeTimeData))
            {
                judgeTimeData = LiveConfig.noteTypeJudgeData.JudgeTimes[JudgeFrameType.Normal];
            }
            return judgeTimeData.BadBeforeJudgeTime > offsetJudgeTime && -judgeTimeData.BadAfterJudgeTime < offsetJudgeTime;
        }

        public static void CalcExcuteNoteLane(NoteBase noteBase, ref INote currentNote, ref INote nextNote, ref MusicScoreInfo currentFrameInfo, MusicScoreInfo musicScoreInfo, INote childNote)
        {
            if (noteBase == null || currentNote == null || nextNote == null)
            {
                return;
            }

            float progress = Mathf.Clamp01(LiveConfig.GetNoteLineParentProgress(currentFrameInfo.time, currentNote, nextNote));
            noteBase.LaneStartF = Mathf.Lerp(currentNote.DefaultLeftLane, nextNote.DefaultLeftLane, progress);
            noteBase.LaneEndF = Mathf.Lerp(currentNote.DefaultRightLane, nextNote.DefaultRightLane, progress);

            if (childNote != null)
            {
                float elapsedAfterEnd = Mathf.Max(currentFrameInfo.time - childNote.MusicScoreInfo.time, 0f);
                float elapsedFromStart = currentFrameInfo.time - musicScoreInfo.time;
                noteBase.OffsetJudgeTime = Mathf.Min(elapsedAfterEnd, elapsedFromStart);
            }
        }

        public static int CalculateTotalComboCount(MusicScore musicScore)
        {
            if (musicScore?.NoteArray == null)
            {
                return 0;
            }

            int count = 0;
            foreach (NoteBase rootNote in musicScore.NoteArray)
            {
                if (rootNote?.NoteList == null)
                {
                    continue;
                }

                foreach (NoteBase note in rootNote.NoteList)
                {
                    if (note != null && note.HasJudgment)
                    {
                        count++;
                    }
                }
            }

            return count;
        }
    }
}

namespace Sekai.Live
{
    public static class LiveConfig
    {
        public struct NoteTypeJudgeData
        {
            public int MissMesh;
            public Dictionary<JudgeFrameType, JudgeTimeData> JudgeTimes;
            public float JudgeTimeBefore;
            public float JudgeTimeAfter;
        }

        public static readonly string ConfigBundleNamePath = "live/config/LiveBundleBuildData";
        public static readonly float JustPerfectJudgeTimeHalf = 1f / 120f;
        public static readonly float JudgeTime = 0.125f;
        public static NoteTypeJudgeData noteTypeJudgeData = CreateDefaultJudgeData();

        public static float GetNoteLineParentProgress(float time, INote startNote, INote endNote)
        {
            float duration = endNote.MusicScoreInfo.time - startNote.MusicScoreInfo.time;
            // 0x2D3A630: preserve the original single-precision subtraction
            // order; the algebraically equivalent elapsed/duration can round differently.
            float progress = 1f - UnityEngine.Mathf.Clamp01((endNote.MusicScoreInfo.time - time) / duration);
            return GetNoteLineCenterProgress(progress, startNote);
        }

        public static float GetNoteLineCenterProgress(float t, INote startNote)
        {
            t = UnityEngine.Mathf.Clamp01(t);
            return startNote?.LineType switch
            {
                NoteLineType.EaseOut => (2f - t) * t,
                NoteLineType.EaseIn => t * t,
                _ => t
            };
        }

        public static bool IsLongEndJudgeTime(float offsetTime)
        {
            return -noteTypeJudgeData.JudgeTimeAfter <= offsetTime && noteTypeJudgeData.JudgeTimeBefore >= offsetTime;
        }

        public static (NoteResult, NoteResultDescription) CalculateDefaultNoteResult(INote note, float time)
        {
            return GetJudgeResultInternal(note.MusicScoreInfo.time - time, note.Type == NoteType.Critical ? JudgeFrameType.Normal_Critical : JudgeFrameType.Normal, true);
        }

        public static (NoteResult, NoteResultDescription) CalculateLongStartNoteResult(INote note, float time)
        {
            return GetJudgeResultInternal(note.MusicScoreInfo.time - time, note.Type == NoteType.Critical ? JudgeFrameType.Long_Critical : JudgeFrameType.Long, true);
        }

        public static (NoteResult, NoteResultDescription) CalculateLongEndNoteResult(INote note, float time)
        {
            return GetJudgeResultInternal(note.MusicScoreInfo.time - time, note.Type == NoteType.Critical ? JudgeFrameType.Long_End_Critical : JudgeFrameType.Long_End, true);
        }

        public static (NoteResult, NoteResultDescription) CalculateFlickNoteResult(INote note, float time, bool isDirection)
        {
            return GetJudgeResultInternal(note.MusicScoreInfo.time - time, note.Type == NoteType.Critical ? JudgeFrameType.Flick_Critical : JudgeFrameType.Flick, isDirection);
        }

        public static (NoteResult, NoteResultDescription) CalculateLongEndFlickNoteResult(INote note, float time, bool isDirection)
        {
            return GetJudgeResultInternal(note.MusicScoreInfo.time - time, note.Type == NoteType.Critical ? JudgeFrameType.Long_End_Flick_Critical : JudgeFrameType.Long_End_Flick, isDirection);
        }

        public static (NoteResult, NoteResultDescription) CalculateFrictionFlickNoteResult(INote note, float time, bool isDirection)
        {
            return GetJudgeResultInternal(note.MusicScoreInfo.time - time, note.Type == NoteType.Critical ? JudgeFrameType.Friction_Flick_Critical : JudgeFrameType.Friction_Flick, isDirection);
        }

        private static (NoteResult, NoteResultDescription) GetJudgeResultInternal(float offset, JudgeFrameType judgeFrameType, bool isDirection)
        {
            JudgeTimeData data = noteTypeJudgeData.JudgeTimes.TryGetValue(judgeFrameType, out JudgeTimeData judgeTimeData)
                ? judgeTimeData
                : noteTypeJudgeData.JudgeTimes[JudgeFrameType.Normal];

            float perfectAfter = -data.PerfectAfterJudgeTime;
            if (isDirection)
            {
                if (-JustPerfectJudgeTimeHalf <= offset && JustPerfectJudgeTimeHalf >= offset)
                {
                    return (NoteResult.JustPerfect, GetNoteResultDescription(offset));
                }
                if (data.PerfectBeforeJudgeTime >= offset && perfectAfter <= offset)
                {
                    return (NoteResult.Perfect, GetNoteResultDescription(offset));
                }
            }
            else if (data.PerfectBeforeJudgeTime >= offset && perfectAfter <= offset)
            {
                return (NoteResult.Great, NoteResultDescription.FlickMiss);
            }

            if (data.GreatBeforeJudgeTime >= offset && -data.GreatAfterJudgeTime <= offset)
            {
                return (NoteResult.Great, GetNoteResultDescription(offset));
            }
            if (data.GoodBeforeJudgeTime >= offset && -data.GoodAfterJudgeTime <= offset)
            {
                return (NoteResult.Good, GetNoteResultDescription(offset));
            }
            if (data.BadBeforeJudgeTime >= offset && -data.BadAfterJudgeTime <= offset)
            {
                return (NoteResult.Bad, GetNoteResultDescription(offset));
            }
            return (NoteResult.Miss, GetNoteResultDescription(offset));
        }

        private static NoteResultDescription GetNoteResultDescription(float judgeOffsetTime)
        {
            if (-JustPerfectJudgeTimeHalf <= judgeOffsetTime && JustPerfectJudgeTimeHalf >= judgeOffsetTime)
            {
                return NoteResultDescription.Just;
            }
            return judgeOffsetTime > JustPerfectJudgeTimeHalf ? NoteResultDescription.Fast : NoteResultDescription.Late;
        }

        private static NoteTypeJudgeData CreateDefaultJudgeData()
        {
            Dictionary<JudgeFrameType, JudgeTimeData> judgeTimes = new Dictionary<JudgeFrameType, JudgeTimeData>();
            JudgeTimeData normal = new JudgeTimeData(JudgeFrameType.Normal, 0.05f, 0.05f, 0.08f, 0.08f, 0.1f, 0.1f, 0.125f, 0.125f);
            foreach (JudgeFrameType type in Enum.GetValues(typeof(JudgeFrameType)))
            {
                if (type != JudgeFrameType.Undefined)
                {
                    judgeTimes[type] = normal;
                }
            }
            return new NoteTypeJudgeData
            {
                MissMesh = 3,
                JudgeTimes = judgeTimes,
                JudgeTimeBefore = 0.125f,
                JudgeTimeAfter = 0.125f
            };
        }
    }
}

namespace Sekai.MusicScoreMaker.Ingame.Utilities
{
    public static class MusicScoreMakerUtility
    {
        private const int TICKS_PER_BAR = 1920;

        public static string FormatTimeSignatureText(float timeSignature)
        {
            if (UnityEngine.Mathf.Approximately(timeSignature, 2f)) return "2/4";
            if (UnityEngine.Mathf.Approximately(timeSignature, 3f)) return "3/4";
            if (UnityEngine.Mathf.Approximately(timeSignature, 4f)) return "4/4";
            if (UnityEngine.Mathf.Approximately(timeSignature, 5f)) return "5/4";
            if (UnityEngine.Mathf.Approximately(timeSignature, 6f)) return "6/4";
            if (UnityEngine.Mathf.Approximately(timeSignature, 7f)) return "7/4";
            if (UnityEngine.Mathf.Approximately(timeSignature, 8f)) return "8/4";
            if (timeSignature <= 0f) return "4/4";
            int[] denominators = { 4, 8, 16, 2, 1, 32 };
            foreach (int denominator in denominators)
            {
                float numerator = denominator * timeSignature * 0.25f;
                int roundedNumerator = (int)Math.Round(numerator);
                if (roundedNumerator >= 1 && Math.Abs(numerator - roundedNumerator) < 0.001f)
                {
                    return $"{roundedNumerator}/{denominator}";
                }
            }
            return "4/4";
        }

        public static long CalculateTicksFromBarAndProgressSorted(int bar, float barProgress, List<MusicScoreInfo> sortedInfos)
        {
            if (sortedInfos == null || sortedInfos.Count == 0)
            {
                return 1920L * bar + (long)Math.Round(barProgress * 1920f);
            }
            long ticks = 0L;
            int currentBar = 0;
            float currentBarLength = TICKS_PER_BAR;
            for (int i = 0; i < sortedInfos.Count; i++)
            {
                MusicScoreInfo info = sortedInfos[i];
                int nextBar = Math.Min(bar, info.bar);
                if (nextBar - currentBar >= 1)
                {
                    ticks += (long)(currentBarLength * (nextBar - currentBar));
                    currentBar = nextBar;
                }
                if (info.bar > bar || (info.bar == bar && info.barProgress > barProgress))
                {
                    break;
                }
                currentBarLength = info.timeSignature * 0.25f * TICKS_PER_BAR;
            }
            if (bar - currentBar >= 1)
            {
                ticks += (long)(currentBarLength * (bar - currentBar));
            }
            return ticks + (long)Math.Round(currentBarLength * barProgress);
        }

        public static List<MusicScoreInfo> CreateSortedMusicScoreInfoList(MusicScoreInfo[] infos)
        {
            List<MusicScoreInfo> result = infos == null ? new List<MusicScoreInfo>() : new List<MusicScoreInfo>(infos);
            result.Sort((a, b) =>
            {
                int compare = a.bar.CompareTo(b.bar);
                return compare != 0 ? compare : a.barProgress.CompareTo(b.barProgress);
            });
            return result;
        }
    }
}
