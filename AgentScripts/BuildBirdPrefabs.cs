using System.Linq;
using System.Text;
using DeadFlock.Characters;
using DeadFlock.GameRoom;
using UnityEditor;
using UnityEngine;

// Replaces the contents of the placeholder bird prefabs (same files/GUIDs, so Lobby and GameRoom update automatically)
// with the real rigged characters: seated pose, chest number tag, BirdIdle. Also rebuilds the corridor walker prefabs.
public static class BuildBirdPrefabs
{
    const float Scale = 1.5f;
    const float SHOULDER_DROP = 14f;
    const float ELBOW_OUT = 0.36f;   // 위팔이 바깥으로 벌어지는 정도
    const float ELBOW_BACK = 0.12f;  // 위팔이 뒤로 가는 정도
    static readonly string[] Birds = { "Pigeon", "Crow", "Owl", "Seagull" };

    static GameObject Model(string bird, Transform parent)
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Characters/Models/{bird}.fbx");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.name = "Model";
        go.transform.SetParent(parent, false);
        go.transform.localScale = Vector3.one * Scale;
        return go;
    }

    // rotate bone so that the direction to its child points at target (world)
    static void Aim(Transform bone, Transform child, Vector3 target)
    {
        var from = child.position - bone.position;
        var to = target - bone.position;
        bone.rotation = Quaternion.FromToRotation(from, to) * bone.rotation;
    }

    // two-bone IK: upper -> mid -> end reaches target, elbow/knee bends toward pole
    static void TwoBone(Transform upper, Transform mid, Transform end, Vector3 target, Vector3 pole)
    {
        float a = Vector3.Distance(upper.position, mid.position);
        float b = Vector3.Distance(mid.position, end.position);
        var root = upper.position;
        var dir = target - root; float d = Mathf.Clamp(dir.magnitude, 0.01f, a + b - 0.001f);
        var n = dir.normalized;
        float x = (a * a - b * b + d * d) / (2 * d);
        float h = Mathf.Sqrt(Mathf.Max(0, a * a - x * x));
        var up = Vector3.ProjectOnPlane(pole - root, n).normalized;
        var midTarget = root + n * x + up * h;
        Aim(upper, mid, midTarget);
        Aim(mid, end, root + n * d);
    }

    static Transform AddNumber(Animator anim, Transform modelRoot)
    {
        var chest = anim.GetBoneTransform(HumanBodyBones.Chest) ?? anim.GetBoneTransform(HumanBodyBones.Spine);
        var txt = new GameObject("Number", typeof(TextMesh));
        // chest patch in the model (Blender coords x=0.063 left, z=0.71 up, y=-0.088 front) -> Unity local (-x, z, -y)
        var world = modelRoot.TransformPoint(new Vector3(-0.0645f, 0.7085f, 0.0895f));
        txt.transform.SetParent(chest, true);
        txt.transform.position = world;
        txt.transform.rotation = Quaternion.LookRotation(-modelRoot.forward, modelRoot.up);
        txt.transform.localScale = Vector3.one * (1f / chest.lossyScale.x) * 1f;
        var tm = txt.GetComponent<TextMesh>();
        tm.text = "A-000"; tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
        tm.fontSize = 64; tm.characterSize = 0.0045f; tm.color = new Color(0.015f, 0.01f, 0.008f); tm.fontStyle = FontStyle.Bold;
        tm.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        txt.GetComponent<MeshRenderer>().sharedMaterial = tm.font.material;
        return txt.transform;
    }

    static GameObject Seated(string bird)
    {
        var root = new GameObject("Placeholder_" + bird).transform;
        var model = Model(bird, root);
        model.transform.localPosition = new Vector3(0, -0.06f, -0.08f);
        var anim = model.GetComponent<Animator>();
        Transform B(HumanBodyBones b) => anim.GetBoneTransform(b);

        // legs: thighs forward on the seat, shins down, feet flat
        foreach (var (hipB, kneeB, footB, s) in new[] {
            (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, -1f),
            (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, 1f) })
        {
            var hip = B(hipB); var knee = B(kneeB); var foot = B(footB);
            var footRot = foot.rotation;
            float thigh = Vector3.Distance(hip.position, knee.position);
            var kneeT = hip.position + new Vector3(s * 0.02f, -0.02f, thigh);
            Aim(hip, knee, kneeT);
            var ankleT = new Vector3(knee.position.x + s * 0.015f, 0.11f, knee.position.z + 0.04f);
            Aim(knee, foot, ankleT);
            foot.rotation = footRot;
        }
        // arms: hands resting forward on the armrests
        foreach (var (upB, loB, haB, s) in new[] {
            (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, -1f),
            (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, 1f) })
        {
            var up = B(upB); var lo = B(loB); var ha = B(haB);
            // drop the shoulder (collarbone) a little so the deltoid follows the arm instead of sticking out
            var sh = up.parent;
            if (sh) sh.rotation = Quaternion.AngleAxis(SHOULDER_DROP * -s, root.forward) * sh.rotation;
            // upper arm hangs almost straight down beside the body, forearm lies forward along the armrest
            float ua = Vector3.Distance(up.position, lo.position), fa = Vector3.Distance(lo.position, ha.position);
            var elbowDir = new Vector3(s * ELBOW_OUT, -1f, ELBOW_BACK).normalized;
            Aim(up, lo, up.position + elbowDir * ua);
            var wrist = lo.position + new Vector3(s * 0.02f, -0.05f, 1f).normalized * fa;
            Aim(lo, ha, wrist);
            // palm down, fingers forward
            var fwd = new Vector3(0, -0.15f, 1f).normalized;
            var mid = B(s < 0 ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            var tipRef = mid ? mid : ha.GetChild(0);
            ha.rotation = Quaternion.FromToRotation(tipRef.position - ha.position, fwd) * ha.rotation;
            // roll so the palm faces down and the thumb is on the inner side
            var thumb = B(s < 0 ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal);
            if (thumb)
            {
                var ax = (tipRef.position - ha.position).normalized;
                var cur = Vector3.ProjectOnPlane(thumb.position - ha.position, ax);
                var want = Vector3.ProjectOnPlane(new Vector3(-s, -0.6f, 0), ax);
                ha.rotation = Quaternion.FromToRotation(cur, want) * ha.rotation;
            }
            // relaxed fingers curling over the armrest
            var side = root.right;
            foreach (var (p, m2, d) in s < 0
                ? new[] { (HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal),
                          (HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal),
                          (HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal),
                          (HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal) }
                : new[] { (HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal),
                          (HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal),
                          (HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal),
                          (HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal) })
            {
                foreach (var (bb, ang) in new[] { (p, 18f), (m2, 28f), (d, 18f) })
                {
                    var t = B(bb); if (!t) continue;
                    t.rotation = Quaternion.AngleAxis(ang, side) * t.rotation;
                }
            }
        }

        AddNumber(anim, model.transform);
        var idle = root.gameObject.AddComponent<BirdIdle>();
        idle.Setup(B(HumanBodyBones.Chest) ?? B(HumanBodyBones.Spine), B(HumanBodyBones.Head));
        foreach (var r in root.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        var path = $"Assets/Prefabs/Characters/Placeholder_{bird}.prefab";
        var prefab = PrefabUtility.SaveAsPrefabAsset(root.gameObject, path);
        Object.DestroyImmediate(root.gameObject);
        return prefab;
    }

    static GameObject Walker(string bird)
    {
        var root = new GameObject("Walker_" + bird).transform;
        var model = Model(bird, root);
        model.transform.localPosition = new Vector3(0, 0.143f * Scale, 0);
        var anim = model.GetComponent<Animator>();
        Transform B(HumanBodyBones b) => anim.GetBoneTransform(b);
        foreach (var (upB, loB, haB, s) in new[] {
            (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, -1f),
            (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, 1f) })
        {
            var up = B(upB); var lo = B(loB); var ha = B(haB);
            float a = Vector3.Distance(up.position, lo.position);
            Aim(up, lo, up.position + new Vector3(s * 0.06f, -a, 0.01f));
            float b = Vector3.Distance(lo.position, ha.position);
            Aim(lo, ha, lo.position + new Vector3(s * 0.01f, -b, 0.03f));
            ha.rotation = Quaternion.FromToRotation(ha.GetChild(0).position - ha.position, Vector3.down) * ha.rotation;
        }
        AddNumber(anim, model.transform);
        var w = root.gameObject.AddComponent<CorridorWalker>();
        var so = new SerializedObject(w);
        so.FindProperty("boneMode").boolValue = true;
        so.FindProperty("legL").objectReferenceValue = B(HumanBodyBones.LeftUpperLeg);
        so.FindProperty("legR").objectReferenceValue = B(HumanBodyBones.RightUpperLeg);
        so.FindProperty("kneeL").objectReferenceValue = B(HumanBodyBones.LeftLowerLeg);
        so.FindProperty("kneeR").objectReferenceValue = B(HumanBodyBones.RightLowerLeg);
        so.FindProperty("armL").objectReferenceValue = B(HumanBodyBones.LeftUpperArm);
        so.FindProperty("armR").objectReferenceValue = B(HumanBodyBones.RightUpperArm);
        so.FindProperty("body").objectReferenceValue = model.transform;
        so.ApplyModifiedPropertiesWithoutUndo();
        var path = $"Assets/Prefabs/Corridor/Walker_{bird}.prefab";
        var prefab = PrefabUtility.SaveAsPrefabAsset(root.gameObject, path);
        Object.DestroyImmediate(root.gameObject);
        return prefab;
    }

    public static string Run()
    {
        var sb = new StringBuilder();
        foreach (var b in Birds)
        {
            var p = Seated(b);
            var w = Walker(b);
            sb.Append($"{b}: seated={(p != null)} walker={(w != null)}; ");
        }
        AssetDatabase.SaveAssets();
        return sb.ToString();
    }
}
