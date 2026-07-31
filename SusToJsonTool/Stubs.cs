using Newtonsoft.Json;

namespace MessagePack
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct)]
    internal sealed class MessagePackObjectAttribute : Attribute
    {
        public MessagePackObjectAttribute(bool keyAsPropertyName) { }
    }

    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    internal sealed class KeyAttribute : Attribute
    {
        public KeyAttribute(int key) { }
        public KeyAttribute(string key) { }
    }

    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    internal sealed class IgnoreMemberAttribute : Attribute { }
}

namespace Beebyte.Obfuscator
{
    [AttributeUsage(AttributeTargets.All)]
    internal sealed class SkipAttribute : Attribute { }
}

namespace JetBrains.Annotations
{
    [AttributeUsage(AttributeTargets.All)]
    internal sealed class CanBeNullAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.All)]
    internal sealed class NotNullAttribute : Attribute { }
}

namespace UnityEngine
{
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class SerializeFieldAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public sealed class TooltipAttribute : Attribute
    {
        public TooltipAttribute(string tooltip) { }
    }

    public class Object { }
    public class ScriptableObject : Object { }

    public static class Resources
    {
        public static T Load<T>(string path) where T : class
        {
            if (typeof(T).FullName == "Sekai.Live.LiveBundleBuildData")
            {
                return Sekai.Live.LiveBundleBuildData.CreateDefaultForSusTool() as T;
            }
            return null;
        }
    }

    public static class Mathf
    {
        public static bool Approximately(float a, float b)
        {
            return Math.Abs(a - b) <= Math.Max(1E-06f * Math.Max(Math.Abs(a), Math.Abs(b)), 1.121039E-44f * 8f);
        }

        public static float Clamp01(float value)
        {
            if (value <= 0f || float.IsNaN(value)) return 0f;
            return value >= 1f ? 1f : value;
        }

        public static float Clamp(float value, float min, float max)
        {
            if (value < min) return min;
            return value > max ? max : value;
        }

        public static float Max(float a, float b) => Math.Max(a, b);
        public static int Max(int a, int b) => Math.Max(a, b);
        public static float Min(float a, float b) => Math.Min(a, b);
        public static int Min(int a, int b) => Math.Min(a, b);
        public static float Pow(float f, float p) => (float)Math.Pow(f, p);
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static int FloorToInt(float value) => (int)Math.Floor(value);
        public static int CeilToInt(float value) => (int)Math.Ceiling(value);
        public static int RoundToInt(float value) => (int)Math.Round(value);
    }

    public static class Time
    {
        public static int frameCount;
        public static float deltaTime;
    }

    public struct Vector2
    {
        public float x;
        public float y;
        public Vector2(float x, float y)
        {
            this.x = x;
            this.y = y;
        }

        public static Vector2 up => new Vector2(0f, 1f);
        public float sqrMagnitude => x * x + y * y;
        public float magnitude => (float)Math.Sqrt(sqrMagnitude);
        public Vector2 normalized
        {
            get
            {
                float mag = magnitude;
                return mag > 1E-05f ? new Vector2(x / mag, y / mag) : new Vector2(0f, 0f);
            }
        }

        public static float Dot(Vector2 lhs, Vector2 rhs) => lhs.x * rhs.x + lhs.y * rhs.y;
        public static Vector2 operator /(Vector2 value, float divisor) => new Vector2(value.x / divisor, value.y / divisor);
        public static Vector2 operator *(Vector2 value, float multiplier) => new Vector2(value.x * multiplier, value.y * multiplier);
        public static bool operator ==(Vector2 lhs, Vector2 rhs) => lhs.x == rhs.x && lhs.y == rhs.y;
        public static bool operator !=(Vector2 lhs, Vector2 rhs) => !(lhs == rhs);
        public override bool Equals(object obj) => obj is Vector2 other && this == other;
        public override int GetHashCode() => HashCode.Combine(x, y);
    }

    namespace InputSystem
    {
        public enum TouchPhase
        {
            None,
            Began,
            Moved,
            Stationary,
            Ended,
            Canceled
        }

        public static class InputExtensions
        {
            public static bool IsEndedOrCanceled(TouchPhase phase)
            {
                return phase == TouchPhase.Ended || phase == TouchPhase.Canceled;
            }
        }
    }
}

namespace Sekai.Live
{
    public class LiveBundleBuildData : UnityEngine.ScriptableObject
    {
        public static int ToolLongNoteComboBeat = 8;

        public int LongNoteComboBeat => ToolLongNoteComboBeat;
        public float NormalNoteOffsetX { get; set; } = 1.25f;
        public float FlickNoteOffsetX { get; set; } = 1.5f;
        public float LongNoteOffsetX { get; set; } = 1.5f;
        public float FlickDistance { get; set; } = 0.083333f;

        public static LiveBundleBuildData CreateDefaultForSusTool() => new LiveBundleBuildData();
    }

    public enum EventState
    {
        Wait = 0,
        Done = 1
    }

    public enum NoteState
    {
        Wait = 0,
        Playing = 1,
        InputBegan = 2,
        Input = 3,
        Last = 4,
        Release = 5,
        Done = 6
    }

    public enum NoteResult
    {
        None = 0,
        Miss = 1,
        Pass = 2,
        Bad = 3,
        Auto = 4,
        Good = 5,
        Great = 6,
        Perfect = 7,
        JustPerfect = 8
    }

    public enum NoteResultDescription
    {
        None = 0,
        Fast = 1,
        Late = 2,
        Just = 3,
        FlickMiss = 4
    }

    public struct JudgeTimeData
    {
        public readonly JudgeFrameType NoteType { get; }
        public float PerfectBeforeJudgeTime { get; private set; }
        public float PerfectAfterJudgeTime { get; private set; }
        public float GreatBeforeJudgeTime { get; private set; }
        public float GreatAfterJudgeTime { get; private set; }
        public float GoodBeforeJudgeTime { get; private set; }
        public float GoodAfterJudgeTime { get; private set; }
        public float BadBeforeJudgeTime { get; private set; }
        public float BadAfterJudgeTime { get; private set; }

        public JudgeTimeData(JudgeFrameType noteType, float perfectBeforeJudgeTime, float perfectAfterJudgeTime, float greatBeforeJudgeTime, float greatAfterJudgeTime, float goodBeforeJudgeTime, float goodAfterJudgeTime, float badBeforeJudgeTime, float badAfterJudgeTime)
        {
            NoteType = noteType;
            PerfectBeforeJudgeTime = perfectBeforeJudgeTime;
            PerfectAfterJudgeTime = perfectAfterJudgeTime;
            GreatBeforeJudgeTime = greatBeforeJudgeTime;
            GreatAfterJudgeTime = greatAfterJudgeTime;
            GoodBeforeJudgeTime = goodBeforeJudgeTime;
            GoodAfterJudgeTime = goodAfterJudgeTime;
            BadBeforeJudgeTime = badBeforeJudgeTime;
            BadAfterJudgeTime = badAfterJudgeTime;
        }
    }

    public struct LiveTouch
    {
        public int touchId;
        public UnityEngine.Vector2 delta;
        public float musicTime;
        public UnityEngine.InputSystem.TouchPhase phase;
    }
}

namespace Sekai
{
    public enum JudgeFrameType
    {
        Undefined = 0,
        Normal = 1,
        Flick = 2,
        Long = 3,
        Long_End = 4,
        Long_End_Flick = 5,
        Normal_Critical = 6,
        Flick_Critical = 7,
        Long_Critical = 8,
        Long_End_Critical = 9,
        Long_End_Flick_Critical = 10,
        Friction = 11,
        Friction_Critical = 12,
        Friction_Flick = 13,
        Friction_Flick_Critical = 14,
        Friction_Long = 15,
        Friction_Long_Critical = 16,
        Friction_Long_End = 17,
        Friction_Long_End_Critical = 18
    }

    public enum MVQualityType { Low = 0 }

    public class LiveSettingData
    {
        public static bool ToolIsMirror;
        public static bool ToolShowPair = true;

        public bool IsMirror { get; set; }
        public bool UseSimultaneousPushingLine { get; set; } = true;

        public static LiveSettingData LoadFromStorage()
        {
            return new LiveSettingData
            {
                IsMirror = ToolIsMirror,
                UseSimultaneousPushingLine = ToolShowPair
            };
        }
    }
}
