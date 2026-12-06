#nullable enable
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Felix.Runtime.Presentation
{
    [DisallowMultipleComponent]
    public sealed class FieldNpcVisual : MonoBehaviour
    {
        [SerializeField] private Animator skeleton = null!;
        [SerializeField] private AnimationClip idle = null!;
        [SerializeField] private AnimationClip? stance;
        [SerializeField] private SkinnedMeshRenderer? face;
        [SerializeField] private AnimationCurve? leftBlink, rightBlink;
        [SerializeField] private float height;
        private PlayableGraph graph;
        private AnimationMixerPlayable mixer;
        private AnimationClipPlayable idlePose, stancePose;
        private int leftEye = -1, rightEye = -1;
        private float clock, stanceWeight;
        private Transform? listener;
        private Quaternion restFacing;

        internal float Height => height;
        internal void SetConversation(Transform? player) => listener = player;

        private void Awake()
        {
            restFacing = transform.localRotation;
            if (face != null)
            {
                leftEye = face.sharedMesh.GetBlendShapeIndex("LeftEye_Close");
                rightEye = face.sharedMesh.GetBlendShapeIndex("RightEye_Close");
            }
            skeleton.applyRootMotion = false;
            skeleton.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            graph = PlayableGraph.Create("Field NPC " + gameObject.name);
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var output = AnimationPlayableOutput.Create(graph, "NPC skeleton", skeleton);
            mixer = AnimationMixerPlayable.Create(graph, stance == null ? 1 : 2);
            idlePose = Connect(idle, 0);
            if (stance != null) stancePose = Connect(stance, 1);
            output.SetSourcePlayable(mixer);
            mixer.SetInputWeight(0, 1);
            graph.Play();
            graph.Evaluate(0f);
        }

        private AnimationClipPlayable Connect(AnimationClip clip, int slot)
        {
            var playable = AnimationClipPlayable.Create(graph, clip);
            playable.SetApplyFootIK(false);
            playable.SetSpeed(0);
            graph.Connect(playable, 0, mixer, slot);
            return playable;
        }

        private void LateUpdate()
        {
            float dt = listener != null ? Time.unscaledDeltaTime : Time.deltaTime;
            if (dt <= 0f) return;
            Quaternion facing = transform.parent.rotation * restFacing;
            if (listener != null)
            {
                Vector3 toward = Vector3.ProjectOnPlane(listener.position - transform.position, Vector3.up);
                if (toward.sqrMagnitude > .01f) facing = Quaternion.LookRotation(toward);
            }
            transform.rotation = Quaternion.RotateTowards(transform.rotation, facing, 340f * dt);
            clock += dt;
            idlePose.SetTime(Mathf.Repeat(clock, idle.length));
            if (stance != null)
            {
                float phase = Mathf.Repeat(clock, 12f);
                float target = listener != null || phase is > 4f and < 9f ? .94f : 0f;
                stanceWeight = Mathf.MoveTowards(stanceWeight, target, 1.85f * dt);
                stancePose.SetTime(stance.length * .98f);
                mixer.SetInputWeight(0, 1f - stanceWeight);
                mixer.SetInputWeight(1, stanceWeight);
            }
            graph.Evaluate(0f);
            if (face != null && leftBlink != null && rightBlink != null)
            {
                float t = Mathf.Repeat(clock + .61f, 4.31f);
                if (leftEye >= 0) face.SetBlendShapeWeight(leftEye, leftBlink.Evaluate(t));
                if (rightEye >= 0) face.SetBlendShapeWeight(rightEye, rightBlink.Evaluate(t));
            }
        }

        private void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
        }
    }
}
