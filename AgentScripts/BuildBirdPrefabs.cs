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

    // 이름표 천은 어깨·팔 뼈 영향까지 받아서 앉은 자세에서 비스듬히 돌아가 버린다.
    // 천 전체를 가슴 뼈 하나에만 붙여(복사한 메시) 가슴과 함께 반듯하게 움직이게 한다 → 가슴 뼈에 붙은 번호와도 따로 놀지 않음.
    static void RigidPatch(Transform chest, Transform modelRoot)
    {
        foreach (var smr in modelRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (!smr.name.Contains("Patch") || !smr.sharedMesh) continue;
            int ci = System.Array.IndexOf(smr.bones, chest);
            if (ci < 0) { Debug.LogWarning("[Patch] chest bone not in " + smr.name); continue; }
            string path = $"Assets/Characters/Models/{smr.sharedMesh.name.Replace("_Rigid", "")}_Rigid.asset";
            var src = smr.sharedMesh.name.EndsWith("_Rigid") ? smr.sharedMesh : smr.sharedMesh;
            var mesh = Object.Instantiate(src);
            mesh.name = src.name.EndsWith("_Rigid") ? src.name : src.name + "_Rigid";
            var bw = new BoneWeight[mesh.vertexCount];
            for (int i = 0; i < bw.Length; i++) bw[i] = new BoneWeight { boneIndex0 = ci, weight0 = 1f };
            mesh.boneWeights = bw;
            // 앉은 자세에서 팔 쪽 옷이 부풀어 천 바깥쪽을 덮지 않게, 천을 면 방향으로 4mm 띄운다 (메시 단위로 환산)
            float worldW = 0.129f, meshW = Mathf.Max(mesh.bounds.size.x, Mathf.Max(mesh.bounds.size.y, mesh.bounds.size.z));
            float push = meshW > 0 ? 0.004f * meshW / worldW : 0f;
            var vtx = mesh.vertices; var nrm = mesh.normals;
            for (int i = 0; i < vtx.Length; i++) vtx[i] += nrm[i] * push;
            mesh.vertices = vtx; mesh.RecalculateBounds();
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (old) { EditorUtility.CopySerialized(mesh, old); Object.DestroyImmediate(mesh); mesh = old; }
            else AssetDatabase.CreateAsset(mesh, path);
            smr.sharedMesh = mesh;
        }
    }

    static Transform AddNumber(Animator anim, Transform modelRoot)
    {
        var chest = anim.GetBoneTransform(HumanBodyBones.Chest) ?? anim.GetBoneTransform(HumanBodyBones.Spine);
        RigidPatch(chest, modelRoot);
        var txt = new GameObject("Number", typeof(TextMesh));
        // chest patch in the model (Blender coords x=0.063 left, z=0.71 up, y=-0.088 front) -> Unity local (-x, z, -y)
        var world = modelRoot.TransformPoint(new Vector3(-0.0645f, 0.7085f, 0.0895f));
        var fwd = modelRoot.forward;
        // 이름표 천의 실제 모양(지금 자세 그대로)을 구해 글자를 천 한가운데, 천 표면에 바짝 붙이고, 천 폭의 75%에 맞춘다
        float patchW = 0f; Vector3 patchN = fwd;
        foreach (var smr in modelRoot.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!smr.name.Contains("Patch")) continue;
            var baked = new Mesh(); smr.BakeMesh(baked, true);
            var vs = baked.vertices; if (vs.Length == 0) continue;
            // 천 꼭짓점 전체에 평면을 맞춘다 (가장 넓게 퍼진 두 방향 = 천의 가로·세로, 그에 수직 = 천이 향한 방향)
            var pts = new Vector3[vs.Length]; Vector3 avg = Vector3.zero;
            for (int vi = 0; vi < vs.Length; vi++) { pts[vi] = smr.transform.TransformPoint(vs[vi]); avg += pts[vi]; }
            avg /= vs.Length;
            float xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
            foreach (var p in pts) { var d = p - avg; xx += d.x * d.x; xy += d.x * d.y; xz += d.x * d.z; yy += d.y * d.y; yz += d.y * d.z; zz += d.z * d.z; }
            Vector3 Mul(Vector3 v) => new Vector3(xx * v.x + xy * v.y + xz * v.z, xy * v.x + yy * v.y + yz * v.z, xz * v.x + yz * v.y + zz * v.z);
            var a1 = Vector3.Cross(modelRoot.up, fwd).normalized;              // 가로 방향부터 시작
            for (int it = 0; it < 50; it++) a1 = Mul(a1).normalized;
            var a2 = Vector3.ProjectOnPlane(modelRoot.up, a1).normalized;       // 세로 방향
            for (int it = 0; it < 50; it++) { a2 = Vector3.ProjectOnPlane(Mul(a2), a1).normalized; }
            patchN = Vector3.Cross(a1, a2).normalized;
            if (Vector3.Dot(patchN, fwd) < 0) patchN = -patchN;
            // 천 평면 안에서의 가로·세로 범위와, 천 앞면(가장 앞으로 나온 곳)
            float min1 = 1e9f, max1 = -1e9f, min2 = 1e9f, max2 = -1e9f, maxN = -1e9f;
            foreach (var p in pts)
            {
                var d = p - avg;
                float s1 = Vector3.Dot(d, a1), s2 = Vector3.Dot(d, a2), sn = Vector3.Dot(d, patchN);
                min1 = Mathf.Min(min1, s1); max1 = Mathf.Max(max1, s1); min2 = Mathf.Min(min2, s2); max2 = Mathf.Max(max2, s2);
                if (Mathf.Abs(s1) < 0.02f && Mathf.Abs(s2) < 0.015f) maxN = Mathf.Max(maxN, sn);   // 한가운데 근처의 앞면
            }
            if (maxN < -1e8f) maxN = 0f;
            world = avg + a1 * ((min1 + max1) * 0.5f) + a2 * ((min2 + max2) * 0.5f) + patchN * (maxN + 0.001f);   // 천 앞면에서 1mm
            // 팔 쪽 가장자리는 앉은 자세에서 옷 주름에 살짝 덮이므로, 글자를 몸 가운데(지퍼) 쪽으로 1cm 옮긴다
            var toCenter = Vector3.ProjectOnPlane(modelRoot.position - world, modelRoot.up); toCenter = Vector3.Project(toCenter, a1).normalized;
            world += toCenter * 0.01f;
            patchW = max1 - min1;
            Object.DestroyImmediate(baked);
        }
        txt.transform.SetParent(chest, true);
        txt.transform.position = world;
        txt.transform.rotation = Quaternion.LookRotation(-patchN, Vector3.ProjectOnPlane(modelRoot.up, patchN));
        txt.transform.localScale = Vector3.one * (1f / chest.lossyScale.x) * 1f;
        var tm = txt.GetComponent<TextMesh>();
        tm.text = "A-000"; tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
        // 조명을 받지 않는 글자라서 흰색이면 혼자 빛나 보인다 → 천 위 페인트처럼 차분한 회백색
        tm.fontSize = 128; tm.characterSize = 0.0021f; tm.color = new Color(0.58f, 0.58f, 0.55f); tm.fontStyle = FontStyle.Bold;
        tm.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var mr = txt.GetComponent<MeshRenderer>();
        mr.sharedMaterial = tm.font.material;
        txt.AddComponent<WorldText>();   // 몸·벽 너머로 비치지 않게 (깊이 비교 되돌리기)
        if (patchW > 0f)
        {
            float textW = mr.bounds.size.magnitude > 0 ? Vector3.Scale(mr.bounds.size, new Vector3(Mathf.Abs(Vector3.Cross(modelRoot.up, fwd).normalized.x), 0, Mathf.Abs(Vector3.Cross(modelRoot.up, fwd).normalized.z))).magnitude : 0f;
            if (textW > patchW * 0.62f) tm.characterSize *= patchW * 0.62f / textW;   // 넘칠 때만 줄임 (사용자가 정한 크기 유지)
            Debug.Log($"[Number] patch {patchW * 100f:F1}cm text {textW * 100f:F1}cm -> size {tm.characterSize:F5}");
        }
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
