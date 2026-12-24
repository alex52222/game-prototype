using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

/// <summary>Модель NPC и анимация ходьбы (без Animator Controller).</summary>
public class NpcVisual : MonoBehaviour
{
    private PlayableGraph graph;
    private AnimationClipPlayable walk;
    private float walkLength;
    private float walkTime;

    public void Build(GameObject model, AnimationClip walkClip, float height, float yawOffset)
    {
        // Масштаб и сдвиг вешаем на обёртку, чтобы анимация их не перезаписала.
        Transform holder = new GameObject("ModelHolder").transform;
        holder.SetParent(transform, false);

        GameObject instance = model != null
            ? Instantiate(model, holder)
            : GameObject.CreatePrimitive(PrimitiveType.Capsule); // запасной вариант
        instance.transform.SetParent(holder, false);

        foreach (Collider c in instance.GetComponentsInChildren<Collider>())
            Destroy(c);

        FitToHeight(holder, height);
        holder.localRotation = Quaternion.Euler(0f, yawOffset, 0f);

        if (model == null || walkClip == null)
            return;

        Animator animator = instance.GetComponent<Animator>();
        if (animator == null)
            animator = instance.AddComponent<Animator>();
        animator.applyRootMotion = false;

        graph = PlayableGraph.Create("NpcWalk");
        walk = AnimationClipPlayable.Create(graph, walkClip);
        walk.SetSpeed(0); // время двигаем сами, чтобы зациклить клип
        AnimationPlayableOutput.Create(graph, "Animation", animator).SetSourcePlayable(walk);
        graph.Play();
        walkLength = walkClip.length;
    }

    public void Animate(bool moving, float deltaTime)
    {
        if (!graph.IsValid() || walkLength <= 0f)
            return;

        walkTime = moving ? (walkTime + deltaTime) % walkLength : 0f;
        walk.SetTime(walkTime);
    }

    // Приводит модель любого размера к нужному росту и ставит ногами в точку (0,0,0).
    private void FitToHeight(Transform holder, float height)
    {
        Renderer[] renderers = holder.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
            return;

        Bounds bounds = renderers[0].bounds;
        foreach (Renderer r in renderers)
            bounds.Encapsulate(r.bounds);

        if (bounds.size.y <= 0.001f)
            return;

        float scale = height / bounds.size.y;
        Vector3 bottom = transform.InverseTransformPoint(
            new Vector3(bounds.center.x, bounds.min.y, bounds.center.z));

        holder.localScale = Vector3.one * scale;
        holder.localPosition = -bottom * scale;
    }

    private void OnDestroy()
    {
        if (graph.IsValid())
            graph.Destroy();
    }
}
