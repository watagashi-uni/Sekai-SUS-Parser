using Newtonsoft.Json;
using Sekai.Live;
using Sekai.MusicScoreMaker.Ingame.Models;
using Sekai.MusicScoreMaker.Ingame.Utilities;
using NoteBaseType = Sekai.MusicScoreMaker.Ingame.Models.MusicScoreNoteBase.NoteBaseType;

namespace Sekai.MusicScoreMaker.Ingame.Models
{
    public class MusicScoreMakerData
    {
        private int _idCount;

        public int VersionCode { get; set; }
        public List<MusicScoreEventData> MusicScoreEventDataList { get; set; }

        [JsonIgnore]
        public EventBase[] EventArray { get; set; }

        [JsonProperty("EventArray")]
        private EventBase[] SerializedEventArray
        {
            get { return FilterOutSkillFeverEvents(EventArray); }
            set { EventArray = value == null ? Array.Empty<EventBase>() : FilterOutSkillFeverEvents(value); }
        }

        public List<MusicScoreNoteBase> NoteList { get; set; }
        public long MusicScoreTicksMax { get; set; }
        public int MusicId { get; set; }
        public string FullComboDataHash { get; set; }

        public MusicScoreMakerData()
        {
            MusicScoreEventDataList = new List<MusicScoreEventData>();
            NoteList = new List<MusicScoreNoteBase>();
            EventArray = Array.Empty<EventBase>();
            VersionCode = 1;
        }

        public MusicScoreMakerData(MusicScore musicScore)
            : this()
        {
            _idCount = 0;
            if (musicScore == null)
            {
                return;
            }
            AddEventRange(ConvertEventList(musicScore.musicScoreInfoArray));
            EventArray = FilterOutSkillFeverEvents(musicScore.EventArray);
            if (musicScore.NoteArray != null)
            {
                List<MusicScoreInfo> sortedInfos = MusicScoreMakerUtility.CreateSortedMusicScoreInfoList(musicScore.musicScoreInfoArray);
                NoteList = new List<MusicScoreNoteBase>(musicScore.NoteArray.Length * 2);
                foreach (NoteBase note in musicScore.NoteArray)
                {
                    if (note == null)
                    {
                        continue;
                    }
                    NoteList.AddRange(MusicScoreNoteConverter.FromNoteBaseArray(note, GetNewId, sortedInfos));
                }
                SortNoteListByTicks();
            }
            MusicScoreTicksMax = GetMaxTicks();
        }

        public int GetNewId()
        {
            return ++_idCount;
        }

        private void AddEventRange(List<MusicScoreEventData> events)
        {
            if (events == null)
            {
                return;
            }
            MusicScoreEventDataList.AddRange(events);
        }

        private List<MusicScoreEventData> ConvertEventList(MusicScoreInfo[] infos)
        {
            List<MusicScoreEventData> result = new List<MusicScoreEventData>();
            List<MusicScoreInfo> sortedInfos = MusicScoreMakerUtility.CreateSortedMusicScoreInfoList(infos);
            SetFirstEvents(infos, result, sortedInfos);
            if (infos == null)
            {
                return result;
            }
            for (int i = 1; i < infos.Length; i++)
            {
                AddChangedEvent(infos[i], infos[i - 1], result, sortedInfos);
            }
            return result;
        }

        private void SetFirstEvents(MusicScoreInfo[] infos, List<MusicScoreEventData> list, List<MusicScoreInfo> sortedInfos)
        {
            if (infos == null || infos.Length == 0)
            {
                return;
            }
            MusicScoreInfo info = infos[0];
            long ticks = MusicScoreMakerUtility.CalculateTicksFromBarAndProgressSorted(info.bar, info.barProgress, sortedInfos);
            list.Add(CreateEvent(GetNewId(), MusicScoreEventType.BPM, ticks, info.bpm));
            list.Add(CreateEvent(GetNewId(), MusicScoreEventType.TimeSignature, ticks, MusicScoreMakerUtility.FormatTimeSignatureText(info.timeSignature)));
            list.Add(CreateEvent(GetNewId(), MusicScoreEventType.HighSpeed, ticks, info.speedRatio));
            list.Add(CreateEvent(GetNewId(), MusicScoreEventType.SeVolume, ticks, info.seVolume));
        }

        private void AddChangedEvent(MusicScoreInfo info, MusicScoreInfo before, List<MusicScoreEventData> result, List<MusicScoreInfo> sortedInfos)
        {
            long ticks = MusicScoreMakerUtility.CalculateTicksFromBarAndProgressSorted(info.bar, info.barProgress, sortedInfos);
            if (info.bpm != before.bpm)
            {
                result.Add(CreateEvent(GetNewId(), MusicScoreEventType.BPM, ticks, info.bpm));
            }
            if (info.timeSignature != before.timeSignature)
            {
                result.Add(CreateEvent(GetNewId(), MusicScoreEventType.TimeSignature, ticks, MusicScoreMakerUtility.FormatTimeSignatureText(info.timeSignature)));
            }
            if (info.speedRatio != before.speedRatio)
            {
                result.Add(CreateEvent(GetNewId(), MusicScoreEventType.HighSpeed, ticks, info.speedRatio));
            }
            if (info.seVolume != before.seVolume)
            {
                result.Add(CreateEvent(GetNewId(), MusicScoreEventType.SeVolume, ticks, info.seVolume));
            }
        }

        private static MusicScoreEventData CreateEvent(int id, MusicScoreEventType type, long ticks, object changeValue)
        {
            return new MusicScoreEventData { id = id, eventType = type, ticks = ticks, changeValue = changeValue };
        }

        private static EventBase[] FilterOutSkillFeverEvents(EventBase[] eventArray)
        {
            if (eventArray == null)
            {
                return Array.Empty<EventBase>();
            }
            List<EventBase> result = new List<EventBase>(eventArray.Length);
            foreach (EventBase eventBase in eventArray)
            {
                if (eventBase == null || eventBase is SkillEvent || eventBase is FeverStartEvent || eventBase is FeverBeginEvent || eventBase is FeverEndEvent)
                {
                    continue;
                }
                result.Add(eventBase);
            }
            return result.ToArray();
        }

        public long GetMaxTicks()
        {
            long maxTicks = 0L;
            if (NoteList != null)
            {
                foreach (MusicScoreNoteBase note in NoteList)
                {
                    if (note != null && maxTicks < note.ticks)
                    {
                        maxTicks = note.ticks;
                    }
                }
            }
            return maxTicks;
        }

        public void RemoveOverlappingTraceGuideSingleNotes()
        {
            if (NoteList == null || NoteList.Count == 0)
            {
                return;
            }

            HashSet<MusicScoreNoteBase> removeSet = new HashSet<MusicScoreNoteBase>();
            foreach (MusicScoreNoteBase note in NoteList)
            {
                if (note == null || removeSet.Contains(note))
                {
                    continue;
                }
                if (!IsTraceGuideSingleCleanupCategory(note.category) || note.previousConnectionId != -1 || note.nextConnectionId != -1)
                {
                    continue;
                }

                foreach (MusicScoreNoteBase other in NoteList)
                {
                    if (other == null || ReferenceEquals(note, other) || removeSet.Contains(other))
                    {
                        continue;
                    }
                    if (other.ticks == note.ticks
                        && (other.previousConnectionId != -1 || other.nextConnectionId != -1)
                        && IsLaneOverlappingForTraceGuide(note, other))
                    {
                        removeSet.Add(note);
                        break;
                    }
                }
            }

            if (removeSet.Count > 0)
            {
                NoteList.RemoveAll(note => note != null && removeSet.Contains(note));
            }
        }

        private static bool IsLaneOverlappingForTraceGuide(MusicScoreNoteBase a, MusicScoreNoteBase b)
        {
            if (a == null || b == null)
            {
                return false;
            }

            int aStart = Math.Max(0, Math.Min(11, a.laneStart));
            int aEnd = Math.Max(0, Math.Min(11, a.laneEnd));
            if (aEnd < aStart)
            {
                (aStart, aEnd) = (aEnd, aStart);
            }

            int bStart = Math.Max(0, Math.Min(11, b.laneStart));
            int bEnd = Math.Max(0, Math.Min(11, b.laneEnd));
            if (bEnd < bStart)
            {
                (bStart, bEnd) = (bEnd, bStart);
            }

            return aStart <= bEnd && aEnd >= bStart;
        }

        private static bool IsTraceGuideSingleCleanupCategory(NoteCategory category)
        {
            return category == NoteCategory.FrictionHide
                || category == NoteCategory.Guide
                || category == NoteCategory.GuideHidden
                || category == NoteCategory.Hidden;
        }

        private void SortNoteListByTicks()
        {
            if (NoteList != null && NoteList.Count >= 2)
            {
                NoteList.Sort((a, b) =>
                {
                    int result = a.ticks.CompareTo(b.ticks);
                    return result != 0 ? result : a.id.CompareTo(b.id);
                });
            }
        }
    }

    internal static class MusicScoreNoteConverter
    {
        public static MusicScoreNoteBase[] FromNoteBaseArray(NoteBase noteBase, Func<int> getNewId, List<MusicScoreInfo> sortedInfos)
        {
            if (noteBase == null)
            {
                return Array.Empty<MusicScoreNoteBase>();
            }
            MusicScoreNoteBase firstNote = FromNoteBase(noteBase, getNewId, sortedInfos);
            if (noteBase.NoteList == null || noteBase.NoteList.Count < 2)
            {
                return new[] { firstNote };
            }
            MusicScoreNoteBase[] result = new MusicScoreNoteBase[noteBase.NoteList.Count];
            result[0] = firstNote;
            MusicScoreNoteBase previousNote = firstNote;
            for (int i = 1; i < noteBase.NoteList.Count; i++)
            {
                MusicScoreNoteBase currentNote = FromNoteBase(noteBase.NoteList[i], getNewId, sortedInfos);
                previousNote.nextConnectionId = currentNote.id;
                currentNote.previousConnectionId = previousNote.id;
                result[i] = currentNote;
                previousNote = currentNote;
            }
            return result;
        }

        private static MusicScoreNoteBase FromNoteBase(NoteBase noteBase, Func<int> newId, List<MusicScoreInfo> sortedInfos)
        {
            long ticks = MusicScoreMakerUtility.CalculateTicksFromBarAndProgressSorted(noteBase.MusicScoreInfo.bar, noteBase.MusicScoreInfo.barProgress, sortedInfos);
            NoteBaseType baseType = noteBase switch
            {
                GuideEndNote => NoteBaseType.GuideEnd,
                FrictionHideNote => NoteBaseType.FrictionHide,
                FrictionNote => NoteBaseType.Friction,
                GuideHiddenConnectionNote => NoteBaseType.GuideHiddenConnection,
                HiddenConnectionNote => NoteBaseType.HiddenConnection,
                FrictionHideLongNote => NoteBaseType.FrictionHideLong,
                GuideNote => NoteBaseType.Guide,
                FrictionLongNote => NoteBaseType.FrictionLong,
                LongNote => NoteBaseType.Long,
                ConnectionNote => NoteBaseType.Connection,
                FrictionFlickNote => NoteBaseType.FrictionFlick,
                FlickNote => NoteBaseType.Flick,
                LongHoldCombo => NoteBaseType.LongHoldCombo,
                NormalNote => NoteBaseType.Normal,
                _ => NoteBaseType.Normal
            };
            NoteCategory category = noteBase.Category;
            if (noteBase is FrictionHideNote && category == NoteCategory.FrictionHideLong)
            {
                category = NoteCategory.FrictionHide;
            }
            else if (noteBase is FrictionNote && category == NoteCategory.FrictionLong)
            {
                category = NoteCategory.Friction;
            }
            return new MusicScoreNoteBase
            {
                id = newId(),
                ticks = ticks,
                laneStart = noteBase.LaneStart,
                laneEnd = noteBase.LaneEnd,
                category = category,
                type = noteBase.Type,
                speedRatio = noteBase.speedRatio,
                noteLineType = noteBase.LineType,
                noteBaseType = baseType,
                isSkip = noteBase.IsSkip,
                direction = noteBase.Direction,
                previousConnectionId = -1,
                nextConnectionId = -1
            };
        }
    }
}
