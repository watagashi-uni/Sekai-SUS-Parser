using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Sekai.Live;
using UnityEngine;

namespace Sekai.SUS
{
	public class Converter
	{
		private const float DefaultBpm = 120f;
		private const float DefaultTimeSignature = 4f;
		private const float DefaultSpeedRatio = 1f;
		private const float DefaultSeVolume = 1f;
		private const int DefaultTicksPerBeat = 480;
		private const int LaneMaxIndex = 11;

		private static LiveBundleBuildData _cachedLiveBundleBuildData;

		private static LiveSettingData _cachedLiveSettingData;

		private static readonly Regex EventNotesRegex;

		private static readonly Regex NotesSpeedRatioRegex;

		private static readonly Regex EventLongNotesRegex;

		private static readonly Regex BpmRegex;

		private static readonly Regex VolumeRegex;

		private static readonly Regex TicksPerBeatRegex;

		private static readonly Regex HighSpeedRegex;

		private Dictionary<float, Dictionary<int, NoteInfo>> noteInfoDict;

		private Dictionary<float, Dictionary<int, NoteInfo>> guideInfoDict;

		private Dictionary<float, List<EventInfo>> eventInfoDict;

		private List<EventBase> musicScoreEventList;

		private List<NoteBase> musicScoreNoteList;

		private Dictionary<int, LongNote> tmpLong;

		private Dictionary<int, GuideNote> tmpGuide;

		private int ticksPerBeat;

		private List<TimeSignatureInfo> timeSignaturesInfos;

		private Dictionary<string, float> bpmMap;

		private List<BpmInfo> bpmInfos;

		private List<HighSpeedInfo> highSpeedInfos;

		private List<VolumeInfo> volumeInfos;

		private NoteBase tmpPair;

		private FeverBeginEvent tmpFeverBeginEvent;

		private MusicScore musicScore;

		private LiveBundleBuildData liveBundleBuildData;

		private bool isMirror;

		private bool isShowPair;

		public static void InvalidateLiveSettingCache()
		{
			_cachedLiveSettingData = null;
		}

		public MusicScore Convert(string musicScoreData, bool isNeedCombo = true, bool? overrideMirror = null)
		{
			ResetState();
			musicScore = new MusicScore();
			liveBundleBuildData = LoadLiveBundleBuildData();
			_cachedLiveSettingData ??= LiveSettingData.LoadFromStorage();
			isMirror = overrideMirror ?? (_cachedLiveSettingData?.IsMirror ?? false);
			isShowPair = _cachedLiveSettingData?.UseSimultaneousPushingLine ?? true;

			Load(musicScoreData ?? string.Empty);
			ConvertMusicEventList();
			ConvertMusicScoreNoteList(isNeedCombo);
			ResettingNote();
			musicScore.AddNoteArray(musicScoreNoteList.ToArray());
			ConvertEventList();
			musicScore.AddEventArray(musicScoreEventList.ToArray());
			return musicScore;
		}

		private void ConvertMusicEventList()
		{
			// iOS 7.1.0, 0x2C2FC58: sort each source list before the combined
			// timeline. Equal-position events must retain List.Sort's tie behavior.
			List<BpmInfo> bpms = new List<BpmInfo>(bpmInfos);
			List<TimeSignatureInfo> signatures = new List<TimeSignatureInfo>(timeSignaturesInfos);
			List<HighSpeedInfo> speeds = new List<HighSpeedInfo>(highSpeedInfos);
			List<VolumeInfo> volumes = new List<VolumeInfo>(volumeInfos);
			bpms.Sort((a, b) => a.bar != b.bar ? a.bar.CompareTo(b.bar) : a.barProgress.CompareTo(b.barProgress));
			signatures.Sort((a, b) => a.StartBarIndex.CompareTo(b.StartBarIndex));
			speeds.Sort((a, b) => a.BarIndex != b.BarIndex ? a.BarIndex.CompareTo(b.BarIndex) : a.TickOffset.CompareTo(b.TickOffset));
			volumes.Sort((a, b) => a.BarIndex != b.BarIndex ? a.BarIndex.CompareTo(b.BarIndex) : a.TickOffset.CompareTo(b.TickOffset));
			List<MusicBaseEventData> events = new List<MusicBaseEventData>();
			foreach (TimeSignatureInfo info in signatures)
			{
				events.Add(new TimeSignatureEventData(info.StartBarIndex, info.TimeSignature));
			}
			foreach (HighSpeedInfo info in speeds)
			{
				events.Add(new HighSpeedEventData(info.BarIndex, info.TickOffset, info.SpeedRatio));
			}
			foreach (VolumeInfo info in volumes)
			{
				events.Add(new VolumeEventData(info.BarIndex, info.TickOffset, info.Volume));
			}
			foreach (BpmInfo info in bpms)
			{
				events.Add(new BpmEventData(info.bar, info.barProgress, info.bpm));
			}
			events.Sort((a, b) => a.barIndex != b.barIndex ? a.barIndex.CompareTo(b.barIndex)
				: GetBarProgress(a, signatures).CompareTo(GetBarProgress(b, signatures)));
			List<MusicScoreInfo> scoreInfos = ConvertMusicInfo(events.ToArray(), new MusicScoreInfo(0, 0f, 0f, DefaultBpm, DefaultTimeSignature, DefaultSpeedRatio, DefaultSeVolume));
			musicScore.SetMusicScoreInfo(scoreInfos.ToArray());
		}

		private List<MusicScoreInfo> ConvertMusicInfo(MusicBaseEventData[] array, MusicScoreInfo scoreInfo)
		{
			// 0x2C31740: overwrite an exact position in the already sorted stream.
			// Do not group approximately equal positions or add synthetic events.
			List<MusicScoreInfo> scoreInfoList = new List<MusicScoreInfo>(array.Length);
			foreach (MusicBaseEventData data in array)
			{
				float progress = data switch
				{
					TimeSignatureEventData => 0f,
					BpmEventData bpm => bpm.barProgress,
					HighSpeedEventData speed => speed.tickOffset / scoreInfo.timeSignature / ticksPerBeat,
					VolumeEventData volume => volume.tickOffset / scoreInfo.timeSignature / ticksPerBeat,
					_ => 0f
				};
				int existing = scoreInfoList.FindIndex(info => info.bar == data.barIndex && info.barProgress.Equals(progress));
				if (existing >= 0) scoreInfoList.RemoveAt(existing);
				scoreInfo.bar = data.barIndex;
				scoreInfo.barProgress = progress;
				switch (data)
				{
				case TimeSignatureEventData signature: scoreInfo.timeSignature = signature.timeSignature; break;
				case BpmEventData bpm: scoreInfo.bpm = bpm.bpm; break;
				case HighSpeedEventData speed: scoreInfo.speedRatio = speed.speedRatio; break;
				case VolumeEventData volume: scoreInfo.seVolume = volume.seVolume; break;
				}
				scoreInfoList.Add(scoreInfo);
			}
			CalcTime(scoreInfoList);
			return scoreInfoList;
		}

		private static void CalcTime(List<MusicScoreInfo> scoreInfoList)
		{
			if (scoreInfoList == null || scoreInfoList.Count == 0)
			{
				return;
			}

			// 0x2C31D9C: preserve single-precision operation order.
			MusicScoreInfo previous = scoreInfoList[0];
			float duration = previous.timeSignature * 60f / previous.bpm;
			float time = duration * previous.bar + previous.barProgress * duration;
			previous.time = time;
			scoreInfoList[0] = previous;
			for (int i = 1; i < scoreInfoList.Count; i++)
			{
				MusicScoreInfo current = scoreInfoList[i];
				duration = previous.timeSignature * 60f / previous.bpm;
				time += duration * (current.bar - previous.bar) + (current.barProgress - previous.barProgress) * duration;
				current.time = time;
				scoreInfoList[i] = current;
				previous = current;
			}
		}

		private float GetBarProgress(MusicBaseEventData musicBaseEventData, List<TimeSignatureInfo> timeSignatureList)
		{
			switch (musicBaseEventData)
			{
			case TimeSignatureEventData:
				return -100f;
			case BpmEventData bpmEventData:
				return bpmEventData.barProgress;
			case HighSpeedEventData highSpeedEventData:
				return GetTickOffsetBarProgress(highSpeedEventData.barIndex, highSpeedEventData.tickOffset, timeSignatureList);
			case VolumeEventData volumeEventData:
				return GetTickOffsetBarProgress(volumeEventData.barIndex, volumeEventData.tickOffset, timeSignatureList);
			default:
				return 0f;
			}
		}

		private void Load(string musicScoreData)
		{
			string[] lines = musicScoreData.Split('\n');
			foreach (string line in lines)
			{
				if (string.IsNullOrWhiteSpace(line))
				{
					continue;
				}
				if (!LeadHeader(line))
				{
					LoadEvent(line);
				}
			}
		}

		private void ConvertMusicScoreNoteList(bool isNeedCombo)
		{
			musicScoreNoteList.Clear();
			ConvertNoteInfoDictionary(ref noteInfoDict, isNeedCombo);
			ConvertNoteInfoDictionary(ref guideInfoDict, isNeedCombo);
			musicScoreNoteList.Sort((left, right) => left.MusicScoreInfo.time.CompareTo(right.MusicScoreInfo.time));
		}

		private void ConvertNoteInfoDictionary(ref Dictionary<float, Dictionary<int, NoteInfo>> noteInfoDict, bool isNeedCombo)
		{
			int id = 0;
			foreach (float key in noteInfoDict.Keys.OrderBy(value => value).ToArray())
			{
				Dictionary<int, NoteInfo> laneDict = noteInfoDict[key];
				foreach (NoteInfo laneNoteInfo in laneDict.Values.ToArray())
				{
					NoteInfo noteInfo = laneNoteInfo;
					MusicScoreInfo info = MusicScore.GenerateNoteMusicScoreInfo(noteInfo.Bar, noteInfo.BarProgress, musicScore.musicScoreInfoArray);
					int laneStart = noteInfo.Lane;
					int laneEnd = noteInfo.Lane + noteInfo.Width - 1;
					if (isMirror)
					{
						int mirroredStart = LaneMaxIndex - laneEnd;
						int mirroredEnd = LaneMaxIndex - laneStart;
						laneStart = mirroredStart;
						laneEnd = mirroredEnd;
					}
					NoteCategory category = noteInfo.Category;
					switch (category)
					{
					case NoteCategory.Normal:
						ConvertNormalNote(ref id, ref noteInfo, ref info, ref laneStart, ref laneEnd, ref category, isNeedCombo);
						break;
					case NoteCategory.Flick:
						ConvertFlickNote(ref id, ref noteInfo, ref info, ref laneStart, ref laneEnd, ref category, isNeedCombo);
						break;
					case NoteCategory.Long:
						ConvertLongNote(ref id, ref noteInfo, ref info, ref laneStart, ref laneEnd, ref category, isNeedCombo);
						break;
					case NoteCategory.Connection:
						ConvertConnectionNote(ref id, ref noteInfo, ref info, ref laneStart, ref laneEnd, ref category);
						break;
					case NoteCategory.Hidden:
						ConvertHiddenNote(ref id, ref noteInfo, ref info, ref laneStart, ref laneEnd, ref category);
						break;
					case NoteCategory.Friction:
						ConvertFrictionNote(ref id, ref noteInfo, ref info, ref laneStart, ref laneEnd, ref category, isNeedCombo);
						break;
					case NoteCategory.FrictionHide:
						ConvertFrictionHideNote(ref id, ref noteInfo, ref info, ref laneStart, ref laneEnd, ref category, isNeedCombo);
						break;
					case NoteCategory.FrictionLong:
						ConvertFrictionLongNote(ref id, ref noteInfo, ref info, ref laneStart, ref laneEnd, ref category, isNeedCombo);
						break;
					case NoteCategory.FrictionHideLong:
						ConvertFrictionHideLongNote(ref id, ref noteInfo, ref info, ref laneStart, ref laneEnd, ref category, isNeedCombo);
						break;
					case NoteCategory.FrictionFlick:
						ConvertFrictionFlickNote(ref id, ref noteInfo, ref info, ref laneStart, ref laneEnd, ref category, isNeedCombo);
						break;
					case NoteCategory.Guide:
						ConvertGuideNote(ref id, ref noteInfo, ref info, ref laneStart, ref laneEnd, ref category);
						break;
					case NoteCategory.GuideEnd:
						ConvertGuideEndNote(ref id, ref noteInfo, ref info, ref laneStart, ref laneEnd, ref category);
						break;
					case NoteCategory.GuideHidden:
						ConvertGuideHiddenNote(ref id, ref noteInfo, ref info, ref laneStart, ref laneEnd, ref category);
						break;
					}
				}
			}
		}

		private void ConvertNormalNote(ref int id, ref NoteInfo noteInfo, ref MusicScoreInfo info, ref int laneStart, ref int laneEnd, ref NoteCategory category, bool isNeedCombo)
		{
			NoteBase note = new NormalNote(info, id++, laneStart, laneEnd, category, noteInfo.SpeedRatio, noteInfo.Type, global::Sekai.LiveUtility.GetLaneOffset(category, liveBundleBuildData));
			LongJoinCheck(ref noteInfo, ref note, isNeedCombo);
		}

		private void ConvertFlickNote(ref int id, ref NoteInfo noteInfo, ref MusicScoreInfo info, ref int laneStart, ref int laneEnd, ref NoteCategory category, bool isNeedCombo)
		{
			float laneOffset = global::Sekai.LiveUtility.GetLaneOffset(category, liveBundleBuildData);
			float flickDistance = global::Sekai.LiveUtility.ScreenDpiToInch(liveBundleBuildData == null ? 0f : liveBundleBuildData.FlickDistance);
			NoteBase note = new FlickNote(info, id++, laneStart, laneEnd, category, noteInfo.SpeedRatio, noteInfo.Type, ImportDirection(noteInfo.Direction), laneOffset, flickDistance);
			LongJoinCheck(ref noteInfo, ref note, isNeedCombo);
		}

		private void ConvertLongNote(ref int id, ref NoteInfo noteInfo, ref MusicScoreInfo info, ref int laneStart, ref int laneEnd, ref NoteCategory category, bool isNeedCombo)
		{
			NoteBase note = new LongNote(info, id++, laneStart, laneEnd, category, noteInfo.Type, noteInfo.SpeedRatio, global::Sekai.LiveUtility.GetLaneOffset(category, liveBundleBuildData), noteInfo.LineType);
			LongJoinCheck(ref noteInfo, ref note, isNeedCombo);
		}

		private void ConvertGuideNote(ref int id, ref NoteInfo noteInfo, ref MusicScoreInfo info, ref int laneStart, ref int laneEnd, ref NoteCategory category)
		{
			NoteBase note = new GuideNote(info, id++, laneStart, laneEnd, category, noteInfo.Type, liveBundleBuildData, noteInfo.SpeedRatio, noteInfo.LineType);
			GuideJoinCheck(ref noteInfo, ref note);
		}

		private void ConvertGuideEndNote(ref int id, ref NoteInfo noteInfo, ref MusicScoreInfo info, ref int laneStart, ref int laneEnd, ref NoteCategory category)
		{
			NoteBase note = new GuideEndNote(info, id++, laneStart, laneEnd, category, liveBundleBuildData, noteInfo.Type, noteInfo.SpeedRatio, NoteLineType.Linear);
			GuideJoinCheck(ref noteInfo, ref note);
		}

		private void ConvertGuideHiddenNote(ref int id, ref NoteInfo noteInfo, ref MusicScoreInfo info, ref int laneStart, ref int laneEnd, ref NoteCategory category)
		{
			NoteType type = tmpGuide.TryGetValue(noteInfo.LongNo, out GuideNote parent) ? parent.Type : noteInfo.Type;
			NoteBase note = new GuideHiddenConnectionNote(info, id++, laneStart, laneEnd, category, liveBundleBuildData, type, noteInfo.SpeedRatio, noteInfo.LineType);
			note.SetSkip(noteInfo.IsSkip);
			GuideConnectionCheck(noteInfo, note);
		}

		private void ConvertConnectionNote(ref int id, ref NoteInfo noteInfo, ref MusicScoreInfo info, ref int laneStart, ref int laneEnd, ref NoteCategory category)
		{
			NoteType type = tmpLong.TryGetValue(noteInfo.LongNo, out LongNote parent) ? parent.Type : noteInfo.Type;
			NoteBase note = new ConnectionNote(info, id++, laneStart, laneEnd, category, type, noteInfo.SpeedRatio, global::Sekai.LiveUtility.GetLaneOffset(category, liveBundleBuildData), noteInfo.LineType);
			note.SetSkip(noteInfo.IsSkip);
			LongConnectionCheck(noteInfo, note);
		}

		private void ConvertHiddenNote(ref int id, ref NoteInfo noteInfo, ref MusicScoreInfo info, ref int laneStart, ref int laneEnd, ref NoteCategory category)
		{
			NoteType type = tmpLong.TryGetValue(noteInfo.LongNo, out LongNote parent) ? parent.Type : noteInfo.Type;
			NoteBase note = new HiddenConnectionNote(info, id++, laneStart, laneEnd, category, type, noteInfo.SpeedRatio, global::Sekai.LiveUtility.GetLaneOffset(category, liveBundleBuildData), noteInfo.LineType);
			note.SetSkip(noteInfo.IsSkip);
			LongConnectionCheck(noteInfo, note);
		}

		private void ConvertFrictionNote(ref int id, ref NoteInfo noteInfo, ref MusicScoreInfo info, ref int laneStart, ref int laneEnd, ref NoteCategory category, bool isNeedCombo)
		{
			NoteBase note = new FrictionNote(info, id++, laneStart, laneEnd, category, liveBundleBuildData, noteInfo.Type, noteInfo.SpeedRatio, NoteLineType.Linear);
			LongJoinCheck(ref noteInfo, ref note, isNeedCombo);
		}

		private void ConvertFrictionHideNote(ref int id, ref NoteInfo noteInfo, ref MusicScoreInfo info, ref int laneStart, ref int laneEnd, ref NoteCategory category, bool isNeedCombo)
		{
			NoteBase note = new FrictionHideNote(info, id++, laneStart, laneEnd, category, liveBundleBuildData, noteInfo.Type, noteInfo.SpeedRatio, NoteLineType.Linear);
			LongJoinCheck(ref noteInfo, ref note, isNeedCombo);
		}

		private void ConvertFrictionLongNote(ref int id, ref NoteInfo noteInfo, ref MusicScoreInfo info, ref int laneStart, ref int laneEnd, ref NoteCategory category, bool isNeedCombo)
		{
			NoteBase note = new FrictionLongNote(info, id++, laneStart, laneEnd, category, noteInfo.Type, liveBundleBuildData, noteInfo.SpeedRatio, noteInfo.LineType);
			LongJoinCheck(ref noteInfo, ref note, isNeedCombo);
		}

		private void ConvertFrictionHideLongNote(ref int id, ref NoteInfo noteInfo, ref MusicScoreInfo info, ref int laneStart, ref int laneEnd, ref NoteCategory category, bool isNeedCombo)
		{
			NoteBase note = new FrictionHideLongNote(info, id++, laneStart, laneEnd, category, noteInfo.Type, liveBundleBuildData, noteInfo.SpeedRatio, noteInfo.LineType);
			LongJoinCheck(ref noteInfo, ref note, isNeedCombo);
		}

		private void ConvertFrictionFlickNote(ref int id, ref NoteInfo noteInfo, ref MusicScoreInfo info, ref int laneStart, ref int laneEnd, ref NoteCategory category, bool isNeedCombo)
		{
			float laneOffset = global::Sekai.LiveUtility.GetLaneOffset(category, liveBundleBuildData);
			float flickDistance = global::Sekai.LiveUtility.ScreenDpiToInch(liveBundleBuildData == null ? 0f : liveBundleBuildData.FlickDistance);
			NoteBase note = new FrictionFlickNote(info, id++, laneStart, laneEnd, category, noteInfo.SpeedRatio, noteInfo.Type, ImportDirection(noteInfo.Direction), flickDistance, laneOffset);
			LongJoinCheck(ref noteInfo, ref note, isNeedCombo);
		}

		private NoteDirection ImportDirection(NoteDirection direction)
		{
			// 0x2C33A6C / 0x2C34CA4: mirror both the lane and flick direction.
			if (!isMirror) return direction;
			return direction switch
			{
				NoteDirection.Left => NoteDirection.Right,
				NoteDirection.Right => NoteDirection.Left,
				_ => NoteDirection.Default
			};
		}

		private void ConvertEventList()
		{
			foreach (float key in eventInfoDict.Keys.OrderBy(value => value))
			{
				foreach (EventInfo eventInfo in eventInfoDict[key].OrderBy(value => value.BarProgress))
				{
					MusicScoreInfo info = MusicScore.GenerateNoteMusicScoreInfo(eventInfo.Bar, eventInfo.BarProgress, musicScore.musicScoreInfoArray);
					switch (eventInfo.EventType)
					{
					case EventType.Skill:
						musicScoreEventList.Add(new SkillEvent(info));
						break;
					case EventType.FeverBegin:
						tmpFeverBeginEvent = new FeverBeginEvent(info);
						musicScoreEventList.Add(tmpFeverBeginEvent);
						break;
					case EventType.FeverStart:
						if (tmpFeverBeginEvent != null)
						{
							tmpFeverBeginEvent.Setup(CountJudgmentNotesBetween(tmpFeverBeginEvent.MusicScoreInfo.time, info.time));
							tmpFeverBeginEvent = null;
						}
						musicScoreEventList.Add(new FeverStartEvent(info));
						break;
					}
				}
			}
			musicScoreEventList.Sort((left, right) => left.MusicScoreInfo.time.CompareTo(right.MusicScoreInfo.time));
		}

		private void LongJoinCheck(ref NoteInfo noteInfo, ref NoteBase note, bool isNeedCombo)
		{
			// 0x2C354D8: a join closes the active channel, even if the joining
			// note is itself a new long start. Connection points use a different path.
			if (tmpLong.TryGetValue(noteInfo.LongNo, out LongNote parent))
			{
				AddComboNote(noteInfo, note, isNeedCombo, parent, liveBundleBuildData.LongNoteComboBeat, liveBundleBuildData, musicScore.musicScoreInfoArray);
				parent.AddNoteListAndSetupChildNote(note);
				note.SetParentNote(parent);
				tmpLong.Remove(noteInfo.LongNo);
			}
			if (!IsSameTimingSuppressedLongChild(note)) SameTimingCheck(ref note);
			if (note is LongNote longRoot)
			{
				tmpLong[noteInfo.LongNo] = longRoot;
				musicScoreNoteList.Add(note);
			}
			else if (note.ParentNote == null) musicScoreNoteList.Add(note);
		}

		private static void AddComboNote(NoteInfo noteInfo, NoteBase note, bool isNeedCombo, LongNote longNote, int longNoteComboBeat, LiveBundleBuildData liveBundleBuildData, MusicScoreInfo[] musicScoreInfoArray)
		{
			if (!isNeedCombo || note == null || longNote == null || longNoteComboBeat <= 0)
			{
				return;
			}

			int startIndex = Mathf.FloorToInt(longNote.MusicScoreInfo.barProgress * longNoteComboBeat) + 1 + longNote.MusicScoreInfo.bar * longNoteComboBeat;
			int endIndex = Mathf.CeilToInt(note.MusicScoreInfo.barProgress * longNoteComboBeat) - 1 + note.MusicScoreInfo.bar * longNoteComboBeat;
			for (int i = startIndex; i <= endIndex; i++)
			{
				MusicScoreInfo comboInfo = MusicScore.GenerateNoteMusicScoreInfo(i / longNoteComboBeat, i % longNoteComboBeat / (float)longNoteComboBeat, musicScoreInfoArray);
				LongHoldCombo combo = new LongHoldCombo(comboInfo, longNote.Type, 0, noteInfo.SpeedRatio, global::Sekai.LiveUtility.GetLaneOffset(NoteCategory.Combo, liveBundleBuildData));
				longNote.AddHoldCombo(combo);
			}
		}

		private void GuideJoinCheck(ref NoteInfo noteInfo, ref NoteBase note)
		{
			if (tmpGuide.TryGetValue(noteInfo.LongNo, out GuideNote parent))
			{
				parent.AddNoteListAndSetupChildNote(note);
				note.SetParentNote(parent);
				tmpGuide.Remove(noteInfo.LongNo);
			}
			if (note is GuideNote guideRoot)
			{
				tmpGuide[noteInfo.LongNo] = guideRoot;
				musicScoreNoteList.Add(note);
			}
			else if (note.ParentNote == null) musicScoreNoteList.Add(note);
		}

		private void LongConnectionCheck(NoteInfo noteInfo, NoteBase note)
		{
			if (tmpLong.TryGetValue(noteInfo.LongNo, out LongNote parent)) parent.AddConnectionNote(note);
		}

		private void GuideConnectionCheck(NoteInfo noteInfo, NoteBase note)
		{
			if (tmpGuide.TryGetValue(noteInfo.LongNo, out GuideNote parent)) parent.AddConnectionNote(note);
		}

		private void SameTimingCheck(ref NoteBase note)
		{
			if (tmpPair != null)
			{
				if (note == null)
				{
					return;
				}
				if (!Mathf.Approximately(tmpPair.MusicScoreInfo.time, note.MusicScoreInfo.time))
				{
					tmpPair = note;
					return;
				}
				if (note.PairNote is NoteBase notePair)
				{
					SameTimingCheck(ref note, ref notePair);
					return;
				}
				if (tmpPair.PairNote is NoteBase tmpPairPair)
				{
					SameTimingCheck(ref note, ref tmpPairPair);
					return;
				}
				if (isShowPair)
				{
					note.SetPairNote(tmpPair);
					tmpPair.SetPairNote(note);
				}
			}
			tmpPair = note;
		}

		private void SameTimingCheck(ref NoteBase note, ref NoteBase usedNote)
		{
			if (note == null || usedNote == null || tmpPair == null)
			{
				return;
			}
			NoteBase[] notes = new NoteBase[3] { note, usedNote, tmpPair }
				.OrderBy(value => value.LaneStart)
				.ToArray();
			if (isShowPair)
			{
				foreach (NoteBase sameTimingNote in notes)
				{
					ClearPairNoteIfNeeded(sameTimingNote, isShowPair);
				}
				SetPairNoteIfNeeded(notes[0], notes[^1], isShowPair);
			}
			tmpPair = notes[^1];
		}

		private static bool IsSameTimingSuppressedLongChild(NoteBase note)
		{
			return note is FrictionHideNote || note is FrictionHideLongNote;
		}

		private static void SetPairNoteIfNeeded(NoteBase first, NoteBase second, bool isShowPair)
		{
			if (!isShowPair || first == null || second == null)
			{
				return;
			}
			first.SetPairNote(second);
			second.SetPairNote(first);
		}

		private static void ClearPairNoteIfNeeded(NoteBase note, bool isShowPair)
		{
			if (!isShowPair || note?.PairNote is not NoteBase pair)
			{
				return;
			}
			note.SetPairNote(null);
			pair.SetPairNote(null);
		}

		private bool LeadHeader(string line)
		{
			if (line.Contains("#REQUEST \"ticks_per_beat"))
			{
				Match match = TicksPerBeatRegex.Match(line.Replace("\"", string.Empty));
				ticksPerBeat = ParseInt(match.Groups["ticks_per_beat"].Value);
				return false;
			}
			if (line.Contains("#TIL00"))
			{
				LoadHighSpeedInfo(line);
				return true;
			}
			if (line.Contains("#VOLUME"))
			{
				LoadVolumeInfo(line);
				return true;
			}
			if (line.Contains("#BPM"))
			{
				LoadBpmInfo(line);
				return false;
			}
			return false;
		}

		private void LoadBpmInfo(string lineStr)
		{
			Match match = BpmRegex.Match(lineStr);
			if (match.Success)
			{
				bpmMap[match.Groups["bpm_id"].Value] = ParseFloat(match.Groups["bpm"].Value);
			}
		}

		private void LoadHighSpeedInfo(string lineStr)
		{
			string normalized = lineStr.Replace("\"", string.Empty).Replace("#TIL00: ", string.Empty).Replace(", ", "\r");
			highSpeedInfos.Clear();
			foreach (Match match in HighSpeedRegex.Matches(normalized))
			{
				highSpeedInfos.Add(new HighSpeedInfo(
					ParseInt(match.Groups["barIndex"].Value),
					ParseInt(match.Groups["tickOffset"].Value),
					ParseFloat(match.Groups["speedRatio"].Value)));
			}
		}

		private void LoadVolumeInfo(string lineStr)
		{
			string normalized = lineStr.Replace("\"", string.Empty).Replace("#VOLUME: ", string.Empty).Replace(", ", "\r");
			volumeInfos.Clear();
			foreach (Match match in VolumeRegex.Matches(normalized))
			{
				volumeInfos.Add(new VolumeInfo(
					ParseInt(match.Groups["barIndex"].Value),
					ParseInt(match.Groups["tickOffset"].Value),
					ParseFloat(match.Groups["volume"].Value)));
			}
		}

		private void LoadEvent(string lineStr)
		{
			Match eventMatch = EventNotesRegex.Match(lineStr);
			if (eventMatch.Success)
			{
				int eventBar = ParseInt(eventMatch.Groups["bar"].Value);
				string eventType = eventMatch.Groups["event_type"].Value;
				string data = eventMatch.Groups["data"].Value.Replace("\r", string.Empty);
				if (!data.Contains(',')) data = data.Replace(" ", string.Empty);
				bool skipEventDataWithSpeedRatio = data.Contains(",") && (eventType == "02" || eventType == "08");
				if (!skipEventDataWithSpeedRatio && eventType == "02")
				{
					CreateTimeSignaturesEventBarData(eventBar, data);
				}
				else if (!skipEventDataWithSpeedRatio && eventType == "08")
				{
					ParseNoteValues(data, out string[] bpmValues, out _);
					CreateBpmEventBarData(eventBar, bpmValues);
				}
				else if (!skipEventDataWithSpeedRatio && eventType.Length >= 2)
				{
					int laneTypeValue = ParseInt(eventType[0].ToString());
					int laneValue = GetNoteLine(eventType[1].ToString());
					ParseNoteValues(data, out string[] noteValues, out float[] noteSpeedRatios);
					CreateBarData(eventBar, laneTypeValue, laneValue, noteValues, noteSpeedRatios);
				}
			}

			Match longMatch = EventLongNotesRegex.Match(lineStr);
			if (longMatch.Success)
			{
				int bar = ParseInt(longMatch.Groups["bar"].Value);
				int laneType = ParseInt(longMatch.Groups["noteType"].Value);
				int lane = GetNoteLine(longMatch.Groups["lineNo"].Value);
				int parsedLongNo = ParseHexInt(longMatch.Groups["longNo"].Value);
				ParseNoteValues(longMatch.Groups["data"].Value.Replace("\r", string.Empty), out string[] values, out float[] speedRatios);
				CreateNoteBarData(bar, laneType, lane, values, speedRatios, parsedLongNo);
			}
		}

		private void CreateTimeSignaturesEventBarData(int bar, string data)
		{
			if (string.IsNullOrWhiteSpace(data))
			{
				return;
			}
			timeSignaturesInfos.Add(new TimeSignatureInfo(ParseFloat(data), bar));
		}

		private void CreateBpmEventBarData(int bar, string[] values)
		{
			if (values == null || values.Length == 0)
			{
				return;
			}
			for (int i = 0; i < values.Length; i++)
			{
				string value = values[i];
				if (value == "00")
				{
					continue;
				}
				if (bpmMap.TryGetValue(value, out float bpm))
				{
					bpmInfos.Add(new BpmInfo(bpm, bar, i / (float)values.Length));
				}
			}
		}

		private void CreateBarData(int bar, int laneType, int lane, string[] values, float[] speedRatios, int longNo = -1)
		{
			CreateNoteBarData(bar, laneType, lane, values, speedRatios, longNo);
		}

		private void CreateNoteBarData(int bar, int laneType, int lane, string[] values, float[] speedRatios, int longNo = -1)
		{
			if (values == null || values.Length == 0)
			{
				return;
			}
			for (int i = 0; i < values.Length; i++)
			{
				string value = values[i];
				if (string.IsNullOrEmpty(value) || value == "00")
				{
					continue;
				}
				int noteCode = ParseInt(value[0].ToString());
				int width = GetNoteWidth(value[1].ToString());
				float barProgress = i / (float)values.Length;
				float speedRatio = speedRatios != null && i < speedRatios.Length ? speedRatios[i] : DefaultSpeedRatio;

				if (lane == 13 && laneType == 1)
				{
					if (noteCode == 1)
					{
						AddEventInfo(bar, barProgress, EventType.FeverBegin);
					}
					else if (noteCode == 2)
					{
						AddEventInfo(bar, barProgress, EventType.FeverStart);
					}
					continue;
				}

				if (longNo == -1 && laneType == 1)
				{
					switch (noteCode)
					{
					case 1:
						AddNoteInfo(bar, barProgress, lane, width, NoteCategory.Normal, speedRatio);
						break;
					case 2:
						AddNoteInfo(bar, barProgress, lane, width, NoteCategory.Normal, speedRatio, NoteType.Critical);
						break;
					case 3:
						AddNoteInfo(bar, barProgress, lane, width, NoteCategory.Skip, speedRatio);
						break;
					case 4:
						AddEventInfo(bar, barProgress, EventType.Skill);
						break;
					case 5:
						AddNoteInfo(bar, barProgress, lane, width, NoteCategory.Friction, speedRatio);
						break;
					case 6:
						AddNoteInfo(bar, barProgress, lane, width, NoteCategory.Friction, speedRatio, NoteType.Critical);
						break;
					case 7:
						AddNoteInfo(bar, barProgress, lane, width, NoteCategory.FrictionHide, speedRatio);
						break;
					case 8:
						AddNoteInfo(bar, barProgress, lane, width, NoteCategory.FrictionHide, speedRatio, NoteType.Critical);
						break;
					}
				}
				else if (longNo == -1 && laneType == 5)
				{
					switch (noteCode)
					{
					case 1:
						AddNoteInfo(bar, barProgress, lane, width, NoteCategory.Flick, speedRatio);
						break;
					case 2:
						AddNoteInfo(bar, barProgress, lane, width, NoteCategory.Normal, speedRatio, lineType: NoteLineType.EaseIn);
						break;
					case 3:
						AddNoteInfo(bar, barProgress, lane, width, NoteCategory.Flick, speedRatio, direction: NoteDirection.Left);
						break;
					case 4:
						AddNoteInfo(bar, barProgress, lane, width, NoteCategory.Flick, speedRatio, direction: NoteDirection.Right);
						break;
					case 5:
					case 6:
						AddNoteInfo(bar, barProgress, lane, width, NoteCategory.Normal, speedRatio, lineType: NoteLineType.EaseOut);
						break;
					}
				}
				else if (longNo != -1 && laneType == 3)
				{
					switch (noteCode)
					{
					case 1:
						AddNoteInfo(bar, barProgress, lane, width, NoteCategory.Long, speedRatio, longNo: longNo);
						break;
					case 2:
						AddNoteInfo(bar, barProgress, lane, width, NoteCategory.Normal, speedRatio, longNo: longNo);
						break;
					case 3:
						AddNoteInfo(bar, barProgress, lane, width, NoteCategory.Connection, speedRatio, longNo: longNo);
						break;
					case 5:
						AddNoteInfo(bar, barProgress, lane, width, NoteCategory.Hidden, speedRatio, longNo: longNo);
						break;
					}
				}
				else if (longNo != -1 && laneType == 9)
				{
					switch (noteCode)
					{
					case 1:
						AddNoteInfo(bar, barProgress, lane, width, NoteCategory.Guide, speedRatio, longNo: longNo);
						break;
					case 2:
						AddNoteInfo(bar, barProgress, lane, width, NoteCategory.GuideEnd, speedRatio, longNo: longNo);
						break;
					case 3:
					case 5:
						AddNoteInfo(bar, barProgress, lane, width, NoteCategory.GuideHidden, speedRatio, longNo: longNo);
						break;
					}
				}
			}
		}

		private void AddEventInfo(int bar, float barProgress, EventType eventType)
		{
			float key = bar + barProgress;
			if (!eventInfoDict.TryGetValue(key, out List<EventInfo> infos))
			{
				infos = new List<EventInfo>();
				eventInfoDict[key] = infos;
			}
			infos.Add(new EventInfo(bar, barProgress, eventType));
		}

		private void AddNoteInfo(int bar, float barProgress, int lane, int width, NoteCategory category, float speedRatio, NoteType type = NoteType.Default, NoteDirection direction = NoteDirection.Default, NoteLineType lineType = NoteLineType.Linear, int longNo = -1)
		{
			if (width == -1 || lane < 0 || width + lane >= 13)
			{
				return;
			}
			if (!IsGuideCategory(category))
			{
				AddNormalNoteInfo(bar, barProgress, lane, width, category, speedRatio, type, direction, lineType, longNo);
			}
			AddGuideInfo(bar, barProgress, lane, width, category, speedRatio, type, direction, lineType, longNo);
		}

		private void AddNormalNoteInfo(int bar, float barProgress, int lane, int width, NoteCategory category, float speedRatio, NoteType type = NoteType.Default, NoteDirection direction = NoteDirection.Default, NoteLineType lineType = NoteLineType.Linear, int longNo = -1)
		{
			AddNoteInfoToDictionary(noteInfoDict, bar, barProgress, lane, width, category, speedRatio, type, direction, lineType, longNo);
		}

		private void AddGuideInfo(int bar, float barProgress, int lane, int width, NoteCategory category, float speedRatio, NoteType type = NoteType.Default, NoteDirection direction = NoteDirection.Default, NoteLineType lineType = NoteLineType.Linear, int longNo = -1)
		{
			NoteInfo inherited = FindNoteInfo(noteInfoDict, bar + barProgress, lane);
			if (inherited != null)
			{
				if (inherited.Type == NoteType.Critical)
				{
					type = NoteType.Critical;
				}
				else if (inherited.Type != NoteType.Default)
				{
					type = inherited.Type;
				}
				if (inherited.Direction != NoteDirection.Default)
				{
					direction = inherited.Direction;
				}
				if (inherited.LineType != NoteLineType.Linear)
				{
					lineType = inherited.LineType;
				}
			}
			if (IsGuideCategory(category))
			{
				AddNoteInfoToDictionary(guideInfoDict, bar, barProgress, lane, width, category, speedRatio, type, direction, lineType, longNo);
				return;
			}
			NoteInfo guideInfo = FindNoteInfo(guideInfoDict, bar + barProgress, lane);
			guideInfo?.Update(category, type, direction, lineType, speedRatio, longNo);
		}

		private int GetNoteLine(string lineNo)
		{
			return lineNo switch
			{
				"2" => 0,
				"3" => 1,
				"4" => 2,
				"5" => 3,
				"6" => 4,
				"7" => 5,
				"8" => 6,
				"9" => 7,
				"a" => 8,
				"b" => 9,
				"c" => 10,
				"d" => 11,
				"f" => 13,
				"e" => -2,
				_ => -1
			};
		}

		private int GetNoteWidth(string noteWidth)
		{
			return noteWidth switch
			{
				"1" => 1,
				"2" => 2,
				"3" => 3,
				"4" => 4,
				"5" => 5,
				"6" => 6,
				"7" => 7,
				"8" => 8,
				"9" => 9,
				"a" => 10,
				"b" => 11,
				"c" => 12,
				"d" => 13,
				"e" => 14,
				_ => -1
			};
		}

		private void ResettingNote()
		{
			foreach (NoteBase root in musicScoreNoteList)
			{
				NoteBase rootRef = root;
				Resetting(ref rootRef);
			}
		}

		private void Resetting(ref NoteBase data)
		{
			if (data?.ViewNoteList == null)
			{
				return;
			}
			List<INote> viewNotes = data.ViewNoteList.Where(note => note != null && !note.IsSkip).ToList();
			for (int i = 0; i < viewNotes.Count - 1; i++)
			{
				GetSkipData(viewNotes[i], viewNotes[i + 1], ref data);
			}
		}

		private void GetSkipData(INote startNote, INote endNote, ref NoteBase data)
		{
			if (startNote == null || endNote == null || data?.ViewNoteList == null)
			{
				return;
			}
			int startId = startNote.Id;
			int endId = endNote.Id;
			bool inRange = false;
			for (int i = 0; i < data.ViewNoteList.Count; i++)
			{
				INote viewNote = data.ViewNoteList[i];
				if (viewNote == null)
				{
					continue;
				}

				if (viewNote.Id == startId)
				{
					inRange = true;
				}
				if (viewNote.Id == endId)
				{
					return;
				}
				if (!inRange)
				{
					continue;
				}
				if (!viewNote.IsSkip)
				{
					continue;
				}
				// 0x2C392F0: remaining time, not elapsed time. Reversing this
				// numerator makes hidden relay points interpolate widths backwards.
				float rawWidthProgress = (endNote.MusicScoreInfo.time - viewNote.MusicScoreInfo.time)
					/ (endNote.MusicScoreInfo.time - startNote.MusicScoreInfo.time);
				float widthProgress = 1f - Mathf.Clamp01(rawWidthProgress);
				float lineProgress = LiveConfig.GetNoteLineParentProgress(viewNote.MusicScoreInfo.time, startNote, endNote);
				float center = (startNote.LaneStartF + startNote.LaneEndF) * 0.5f
					+ Mathf.Clamp01(lineProgress) * ((endNote.LaneStartF + endNote.LaneEndF) * 0.5f - (startNote.LaneStartF + startNote.LaneEndF) * 0.5f);
				float startWidth = startNote.LaneEndF - startNote.LaneStartF;
				float endWidth = endNote.LaneEndF - endNote.LaneStartF;
				float width = (startWidth + Mathf.Clamp01(widthProgress) * (endWidth - startWidth)) * 0.5f;
				float laneStart = Mathf.Clamp(center - width, 0f, LaneMaxIndex);
				float laneEnd = Mathf.Clamp(center + width, 0f, LaneMaxIndex);
				viewNote.LaneStart = Mathf.FloorToInt(laneStart);
				viewNote.LaneEnd = Mathf.FloorToInt(laneEnd);
				viewNote.LaneStartF = laneStart;
				viewNote.LaneEndF = laneEnd;
				float laneOffset = global::Sekai.LiveUtility.GetLaneOffset(data.Category, liveBundleBuildData);
				viewNote.JudgeLaneStart = laneStart - laneOffset;
				viewNote.JudgeLaneEnd = laneEnd + laneOffset;
			}
		}

		public Converter()
		{
			ResetState();
		}

		static Converter()
		{
			EventNotesRegex = new Regex("^#(?<bar>\\d{3})(?<event_type>[0-9a-z]{2}):(?<data>.+)", RegexOptions.Compiled);
			NotesSpeedRatioRegex = new Regex(@"(?<data>[0-9a-z]{2}),(?<speedRatio>[-]*[0-9]+.?[0-9]*) ", RegexOptions.Compiled);
			EventLongNotesRegex = new Regex("^#(?<bar>\\d{3})(?<noteType>\\d{1})(?<lineNo>[0-9a-z]{1})(?<longNo>[0-9a-z]{1}):(?<data>.+)", RegexOptions.Compiled);
			BpmRegex = new Regex("^#BPM(?<bpm_id>[0-9A-Z]{2}):(?<bpm>.+)", RegexOptions.Compiled);
			VolumeRegex = new Regex(@"(?<barIndex>\d*)'(?<tickOffset>[0-9]*):(?<volume>[-+]?\d*.\d*)[\r]", RegexOptions.Compiled);
			TicksPerBeatRegex = new Regex("^#REQUEST ticks_per_beat (?<ticks_per_beat>\\d+)", RegexOptions.Compiled);
			HighSpeedRegex = new Regex(@"(?<barIndex>\d*)'(?<tickOffset>[0-9]*):(?<speedRatio>[-+]?\d*.\d*)[\r]", RegexOptions.Compiled);
		}

		private void ResetState()
		{
			noteInfoDict = new Dictionary<float, Dictionary<int, NoteInfo>>();
			guideInfoDict = new Dictionary<float, Dictionary<int, NoteInfo>>();
			eventInfoDict = new Dictionary<float, List<EventInfo>>();
			musicScoreEventList = new List<EventBase>();
			musicScoreNoteList = new List<NoteBase>();
			tmpLong = new Dictionary<int, LongNote>();
			tmpGuide = new Dictionary<int, GuideNote>();
			ticksPerBeat = DefaultTicksPerBeat;
			timeSignaturesInfos = new List<TimeSignatureInfo>();
			bpmMap = new Dictionary<string, float>();
			bpmInfos = new List<BpmInfo>();
			highSpeedInfos = new List<HighSpeedInfo>();
			volumeInfos = new List<VolumeInfo>();
			tmpPair = null;
			tmpFeverBeginEvent = null;
		}

		private static LiveBundleBuildData LoadLiveBundleBuildData()
		{
			if (_cachedLiveBundleBuildData == null)
			{
				_cachedLiveBundleBuildData = Resources.Load<LiveBundleBuildData>(LiveConfig.ConfigBundleNamePath);
			}
			return _cachedLiveBundleBuildData;
		}

		private float GetTickOffsetBarProgress(int barIndex, int tickOffset, List<TimeSignatureInfo> timeSignatureList)
		{
			float timeSignature = timeSignatureList[0].TimeSignature;
			for (int i = 1; i < timeSignatureList.Count; i++)
			{
				TimeSignatureInfo info = timeSignatureList[i];
				if (info.StartBarIndex > barIndex) break;
				timeSignature = info.TimeSignature;
			}
			return tickOffset / timeSignature / ticksPerBeat;
		}

		private void AddNoteInfoToDictionary(Dictionary<float, Dictionary<int, NoteInfo>> target, int bar, float barProgress, int lane, int width, NoteCategory category, float speedRatio, NoteType type, NoteDirection direction, NoteLineType lineType, int longNoValue)
		{
			float key = bar + barProgress;
			if (!target.TryGetValue(key, out Dictionary<int, NoteInfo> laneDict))
			{
				laneDict = new Dictionary<int, NoteInfo>();
				target[key] = laneDict;
			}
			if (laneDict.TryGetValue(lane, out NoteInfo noteInfo))
			{
				noteInfo.Update(category, type, direction, lineType, speedRatio, longNoValue);
			}
			else
			{
				laneDict[lane] = new NoteInfo(bar, barProgress, lane, width, category, type, direction, lineType, speedRatio, longNoValue);
			}
		}

		private static NoteInfo FindNoteInfo(Dictionary<float, Dictionary<int, NoteInfo>> source, float key, int lane)
		{
			return source.TryGetValue(key, out Dictionary<int, NoteInfo> laneDict) && laneDict.TryGetValue(lane, out NoteInfo noteInfo) ? noteInfo : null;
		}

		private static bool IsGuideCategory(NoteCategory category)
		{
			return category == NoteCategory.Guide || category == NoteCategory.GuideEnd || category == NoteCategory.GuideHidden;
		}

		private static void ParseNoteValues(string data, out string[] values, out float[] speedRatios)
		{
			List<string> valueList = new List<string>();
			List<float> speedList = new List<float>();
			if (string.IsNullOrEmpty(data))
			{
				values = Array.Empty<string>();
				speedRatios = Array.Empty<float>();
				return;
			}

			if (data.Contains(","))
			{
				foreach (Match match in NotesSpeedRatioRegex.Matches(data))
				{
					if (!match.Success)
					{
						continue;
					}
					valueList.Add(match.Groups["data"].Value);
					speedList.Add(ParseFloat(match.Groups["speedRatio"].Value));
				}
				values = valueList.ToArray();
				speedRatios = speedList.ToArray();
				return;
			}

			// CP.TextUtility.SubstringAtCount: fixed-size chunks, including a
			// final short token. Do not silently skip whitespace or invalid bytes.
			for (int i = 0; i < data.Length; i += 2)
			{
				valueList.Add(data.Substring(i, Math.Min(2, data.Length - i)));
			}
			values = valueList.ToArray();
			speedRatios = null;
		}

		private static int ParseInt(string value)
		{
			return int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture);
		}

		private static int ParseHexInt(string value)
		{
			return int.Parse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
		}

		private static float ParseFloat(string value)
		{
			return float.Parse(value, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture);
		}

		private void SetPairNotes()
		{
			if (!isShowPair)
			{
				return;
			}
			Dictionary<float, List<NoteBase>> notesByTime = new Dictionary<float, List<NoteBase>>();
			foreach (NoteBase root in musicScoreNoteList)
			{
				if (root?.NoteList == null)
				{
					continue;
				}
				foreach (NoteBase note in root.NoteList)
				{
					if (note == null || note.Category == NoteCategory.Combo || note.IsSkip || !note.HasJudgment)
					{
						continue;
					}
					float key = note.MusicScoreInfo.time;
					if (!notesByTime.TryGetValue(key, out List<NoteBase> list))
					{
						list = new List<NoteBase>();
						notesByTime[key] = list;
					}
					list.Add(note);
				}
			}
			foreach (List<NoteBase> list in notesByTime.Values)
			{
				if (list.Count != 2)
				{
					continue;
				}
				list[0].SetPairNote(list[1]);
				list[1].SetPairNote(list[0]);
			}
		}

		private int CountJudgmentNotesBetween(float startTime, float endTime)
		{
			int count = 0;
			foreach (NoteBase root in musicScoreNoteList)
			{
				if (root?.NoteList == null)
				{
					continue;
				}
				foreach (NoteBase note in root.NoteList)
				{
					if (note != null && note.HasJudgment && note.MusicScoreInfo.time >= startTime && note.MusicScoreInfo.time < endTime)
					{
						count++;
					}
				}
			}
			return count;
		}

	}
}
