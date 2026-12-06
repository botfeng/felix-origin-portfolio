#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Felix.Runtime.UI;
using UnityEngine;

namespace Felix.Runtime.Adventure
{
    [Serializable]
    internal sealed class SpringChapter
    {
        [Serializable]
        internal sealed class Step
        {
            public string id="",quest="",kind="",hook="",group="",title="",titleEn="",objective="",objectiveEn="";
            public string speakerZh="",speakerEn="",rewardItem="";
            public bool explicitPoint;
            public float x,y,z;
            public int xp,gold,rewardCount;
            public string[] zh=Array.Empty<string>(),en=Array.Empty<string>();
            internal string Event => "m11.step." + id;
            internal string Title => GameLanguage.Get(id + ".title");
            internal string Objective => GameLanguage.Get(id + ".objective");
            internal string SpeakerKey => id + ".speaker";
            internal Vector3 Position => explicitPoint ? new Vector3(x,y,z) : SpringHooks.PointAt(hook);
            internal IEnumerable<string> Lines => Enumerable.Range(0,zh.Length).Select(i => id + ".line." + i);

            internal void BindText()
            {
                GameLanguage.Register(id + ".title",title,titleEn);
                GameLanguage.Register(id + ".objective",objective,objectiveEn);
                GameLanguage.Register(SpeakerKey,speakerZh.Length > 0 ? speakerZh : title,
                    speakerEn.Length > 0 ? speakerEn : titleEn);
                for (int i=0;i<zh.Length;i++) GameLanguage.Register(id + ".line." + i,zh[i],en[i]);
            }
        }

        [Serializable]
        internal sealed class Encounter
        {
            public string id="",hook="";
            public bool explicitPoint;
            public float x,y,z;
            public string[] wave=Array.Empty<string>();
            internal Vector3 Position => explicitPoint ? new Vector3(x,y,z) : SpringHooks.PointAt(hook);
        }

        public Step[] steps=Array.Empty<Step>();
        public Encounter[] encounters=Array.Empty<Encounter>();
        private static SpringChapter? cached;
        internal static SpringChapter Data => cached ??= Read();

        private static SpringChapter Read()
        {
            var input=Resources.Load<TextAsset>("M11Chapter");
            var result=JsonUtility.FromJson<SpringChapter>(input.text);
            if (result.encounters.Length < 10 || result.steps.Length < 24 ||
                result.steps.Select(s => s.id).Distinct().Count() != result.steps.Length ||
                result.encounters.Select(e => e.id).Distinct().Count() != result.encounters.Length ||
                !result.steps.Select(s => s.quest).Distinct().SequenceEqual(new[]{"CH01-Q01","CH01-Q02","CH01-Q03","CH01-Q04"}))
                throw new InvalidOperationException("Incomplete spring chapter data.");
            foreach (var step in result.steps)
            {
                if (step.zh.Length != step.en.Length || step.kind is not ("talk" or "inspect" or "fight") ||
                    step.kind == "fight" && !result.encounters.Any(e => e.id == step.group))
                    throw new InvalidOperationException("Invalid Spring chapter step " + step.id);
                _=step.Position;
                step.BindText();
            }
            foreach (var group in result.encounters)
            {
                if (group.wave.Length == 0) throw new InvalidOperationException("Empty Spring encounter " + group.id);
                _=group.Position;
            }
            return result;
        }
    }
}
