using UnityEngine;

/// A group of the same animal: put it somewhere and that many live there. Each one gets a slightly different size and
/// one of the tints. Prefabs: Assets/LevelKit/Prefabs/Life.
public class Herd : MonoBehaviour
{
    public enum Animal { Puff, Wiggler, Strider }
    public Animal animal = Animal.Puff;
    [Min(1)] public int count = 5;
    public float radius = 4f;
    public Vector2 size = new Vector2(0.85f, 1.2f);
    public Color[] tints = { Color.white };

    void Start()
    {
        for (int i = 0; i < count; i++)
        {
            Vector2 r = Random.insideUnitCircle * radius;
            Vector3 p = transform.position + new Vector3(r.x, 0f, r.y);
            for (int k = 0; k < 10 && !WalkMap.IsFree(p); k++) { r = Random.insideUnitCircle * radius; p = transform.position + new Vector3(r.x, 0f, r.y); }
            p.y = GroundUtil.Height(p, p.y);
            var go = new GameObject(animal.ToString());
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            go.transform.localScale = Vector3.one * Random.Range(size.x, size.y);
            Critter c = animal == Animal.Puff ? (Critter)go.AddComponent<Puff>() : animal == Animal.Wiggler ? go.AddComponent<Wiggler>() : go.AddComponent<Strider>();
            c.homeRadius = Mathf.Max(2.5f, radius);
            if (tints != null && tints.Length > 0) c.tint = tints[Random.Range(0, tints.Length)];
        }
    }

    void OnDrawGizmos()
    {
        Gizmos.color = new Color(0.5f, 1f, 0.6f, 0.9f);
        Gizmos.DrawWireSphere(transform.position, radius);
#if UNITY_EDITOR
        UnityEditor.Handles.Label(transform.position + Vector3.up * 1.4f, count + " x " + animal);
#endif
    }
}
