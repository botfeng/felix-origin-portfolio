using System;
using System.Linq;
using Felix.Core.Adventure;
using Felix.Data;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Felix.Editor
{
    public static class PrimaryAttackIntegration
    {
        public static void Validate()
        {
            var config = PrimaryAttackCatalog.Load();
            foreach (HeroIdentity body in new[] { HeroIdentity.Female, HeroIdentity.Male })
                foreach (string profession in new[] { TrialCharacter.Swordsman, TrialCharacter.Mage, TrialCharacter.Archer })
                    CheckController(body + "_" + profession.Substring("class.".Length), config.Find(profession));
        }

        private static void CheckController(string role, PrimaryAttackCatalog.Chain chain)
        {
            var hero = Resources.Load<GameObject>("Art033/Created_" + role);
            var animator = hero ? hero.GetComponentInChildren<Animator>(true) : null;
            var baseline = animator ? animator.runtimeAnimatorController as AnimatorController : null;
            var candidate = Resources.Load<AnimatorController>("Art034/Controllers/" + role);
            if (!baseline || !candidate || animator.applyRootMotion || !animator.avatar || !animator.avatar.isHuman ||
                baseline.layers.Length != candidate.layers.Length)
                throw new BuildFailedException("Invalid combat animator binding: " + role);

            var legacy = baseline.layers[0].stateMachine.states.ToDictionary(item => item.state.name, item => item.state);
            var states = candidate.layers[0].stateMachine.states.ToDictionary(item => item.state.name, item => item.state);
            foreach (var pair in legacy)
                if (!states.TryGetValue(pair.Key, out var inherited) || !SameMotion(inherited.motion, pair.Value.motion) ||
                    inherited.speed != pair.Value.speed || inherited.speedParameter != pair.Value.speedParameter ||
                    inherited.speedParameterActive != pair.Value.speedParameterActive)
                    throw new BuildFailedException("A protected locomotion or combat state changed: " + role + "/" + pair.Key);

            foreach (var step in chain.steps)
            {
                if (!states.TryGetValue(step.action, out var state) || state.motion is not AnimationClip clip ||
                    !clip.humanMotion || clip.isLooping || Mathf.Abs(clip.length - step.duration) > 1.01f / 60f)
                    throw new BuildFailedException("Missing or mismatched contact animation: " + role + "/" + step.action);
                var markers = clip.events;
                if (markers.Length != step.hits.Length || markers.Where((marker, index) =>
                    marker.functionName != "Art034Contact" || marker.stringParameter != step.action || marker.intParameter != index ||
                    marker.messageOptions != SendMessageOptions.DontRequireReceiver ||
                    Mathf.Abs(marker.time - step.hits[index].time) > .0001f).Any())
                    throw new BuildFailedException("ART-034 contact markers differ from gameplay: " + role + "/" + step.action);
            }

            for (int index = 1; index < baseline.layers.Length; index++)
                if (!SameMask(baseline.layers[index].avatarMask, candidate.layers[index].avatarMask) ||
                    baseline.layers[index].defaultWeight != candidate.layers[index].defaultWeight ||
                    baseline.layers[index].blendingMode != candidate.layers[index].blendingMode)
                    throw new BuildFailedException("A protected rider or equipment layer changed: " + role);
            Debug.Log("ART-034 verified " + role + " with " + chain.steps.Length + " primary states.");
        }

        private static bool SameMask(AvatarMask a, AvatarMask b)
        {
            if (a == b) return true;
            if (!a || !b || a.transformCount != b.transformCount) return false;
            for (var part = AvatarMaskBodyPart.Root; part < AvatarMaskBodyPart.LastBodyPart; part++)
                if (a.GetHumanoidBodyPartActive(part) != b.GetHumanoidBodyPartActive(part)) return false;
            for (int i = 0; i < a.transformCount; i++)
                if (a.GetTransformPath(i) != b.GetTransformPath(i) ||
                    a.GetTransformActive(i) != b.GetTransformActive(i)) return false;
            return true;
        }

        private static bool SameMotion(Motion a, Motion b)
        {
            if (a == b) return true;
            if (a is not BlendTree left || b is not BlendTree right || left.blendType != right.blendType ||
                left.blendParameter != right.blendParameter || left.blendParameterY != right.blendParameterY) return false;

            var first = left.children;
            var second = right.children;
            if (first.Length != second.Length) return false;
            for (int i = 0; i < first.Length; i++)
                if (first[i].threshold != second[i].threshold || first[i].position != second[i].position ||
                    first[i].timeScale != second[i].timeScale || !SameMotion(first[i].motion, second[i].motion))
                    return false;
            return true;
        }

        public static void Build()
        {
            Validate();
            EditorSceneManager.OpenScene("Assets/Felix/Scenes/Boot.unity", OpenSceneMode.Single);
            M07WorldBuild.BuildMilestone("S02.2", BuildOptions.CompressWithLz4);
        }
    }
}
