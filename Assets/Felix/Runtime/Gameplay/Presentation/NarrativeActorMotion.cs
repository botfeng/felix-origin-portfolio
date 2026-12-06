#nullable enable
using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Felix.Runtime.Presentation
{
    // The local ART-025 adapter supplies the optional foot-contact component after import.
    [DefaultExecutionOrder(310)]
    public sealed class NarrativeActorMotion : MonoBehaviour
    {
        public static Func<Animator,Transform,Action>? BindFootContact;
        private PlayableGraph graph;
        private AnimationClipPlayable animation;
        private Action? releaseFootContact;
        private float started, duration;

        internal void Play(ReviewedActor actor, string key, bool lockFeet)
        {
            Finish();
            var clip = Resources.Load<AnimationClip>("Felix/M101/Motion/" + key);
            if (!clip || !actor.Animator || !actor.Animator.isHuman) return;
            graph = PlayableGraph.Create("Narrative " + key);
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            animation = AnimationClipPlayable.Create(graph,clip);
            animation.SetApplyFootIK(false);
            animation.SetSpeed(0d);
            var output = AnimationPlayableOutput.Create(graph, "Conversation pose", actor.Animator);
            output.SetSourcePlayable(animation);
            started = Time.unscaledTime;
            duration = clip.length;
            releaseFootContact = lockFeet ? BindFootContact?.Invoke(actor.Animator,actor.Model) : null;
            graph.Play();
            graph.Evaluate(0f);
            enabled = true;
        }

        private void LateUpdate()
        {
            if (!graph.IsValid()) return;
            animation.SetTime(Mathf.Min(Time.unscaledTime-started,duration));
            graph.Evaluate(0f);
        }

        internal void Finish()
        {
            releaseFootContact?.Invoke();
            releaseFootContact = null;
            if (graph.IsValid()) graph.Destroy();
        }

        private void OnDisable() => Finish();
    }
}
