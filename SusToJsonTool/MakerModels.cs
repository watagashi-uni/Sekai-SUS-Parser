using MessagePack;
using Newtonsoft.Json;
using Sekai.MusicScoreMaker.Ingame.Models;
using Sekai.Live;
using Sekai.MusicScoreMaker.Ingame.Utilities;

namespace Sekai.MusicScoreMaker.Common
{
    public class MusicScoreMakerRepository
    {
        public MusicScoreMakerData MusicScoreMakerData { get; set; }
        public string BaseMusicScoreId { get; set; }
        public int BaseMusicDifficultyId { get; set; } = -1;
    }
}

namespace Sekai.MusicScoreMaker.Ingame.Models
{
    public enum MusicScoreEventType
    {
        BPM = 0,
        HighSpeed = 1,
        SeVolume = 2,
        TimeSignature = 3
    }

    [MessagePackObject(false)]
    public class MusicScoreEventData
    {
        [Key(0)] public int id;
        [Key(1)] public MusicScoreEventType eventType;
        [Key(2)] public long ticks;
        [Key(3)] public object changeValue;
    }

    [MessagePackObject(false)]
    [Serializable]
    public class MusicScoreNoteBase
    {
        public enum NoteBaseType
        {
            Base = 0,
            Normal = 1,
            Long = 2,
            Flick = 3,
            FrictionFlick = 4,
            Connection = 5,
            HiddenConnection = 6,
            LongHoldCombo = 7,
            FrictionLong = 8,
            FrictionHideLong = 9,
            Guide = 10,
            Friction = 11,
            FrictionHide = 12,
            GuideEnd = 13,
            GuideHiddenConnection = 14
        }

        [Key(0)] public int id;
        [Key(1)] public long ticks;
        [Key(2)] public int laneStart;
        [Key(3)] public int laneEnd;
        [Key(4)] public NoteCategory category;
        [Key(5)] public NoteType type;
        [Key(6)] public float speedRatio;
        [Key(7)] public NoteLineType noteLineType;
        [Key(8)] public NoteBaseType noteBaseType;
        [Key(9)] public int previousConnectionId;
        [Key(10)] public int nextConnectionId;
        [Key(11)] public NoteDirection direction;
        [Key(12)] public bool isSkip;

        [JsonIgnore]
        [IgnoreMember]
        [field: NonSerialized]
        public List<MusicScoreNoteBase> ConnectedNotes { get; private set; }

        [IgnoreMember] public bool IsSingle => previousConnectionId == -1 && nextConnectionId == -1;
        [IgnoreMember] public bool IsConnectedFirst => previousConnectionId == -1 && nextConnectionId != -1;
        [IgnoreMember] public bool IsConnectedLast => previousConnectionId != -1 && nextConnectionId == -1;

        public MusicScoreNoteBase()
        {
            previousConnectionId = -1;
            nextConnectionId = -1;
            ConnectedNotes = new List<MusicScoreNoteBase>();
        }
    }
}
