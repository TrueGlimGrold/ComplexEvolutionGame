using System.Collections.Generic;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// Draws carcasses lying on the ground
    /// (a grey-red lump that shrinks as it rots). Pooled primitives, no colliders.
    /// </summary>
    public class FoodViews
    {
        readonly Transform _root;
        readonly Material _meatMat;
        readonly List<GameObject> _meat = new List<GameObject>();

        public FoodViews(Transform parent)
        {
            _root = new GameObject("Food on the ground") { hideFlags = HideFlags.DontSave }.transform;
            _root.SetParent(parent, false);
            _meatMat = new Material(Shader.Find("Standard")) { color = new Color(0.55f, 0.32f, 0.30f), hideFlags = HideFlags.DontSave };
        }

        public void Sync(EvolutionSim sim)
        {
            Fill(_meat, sim.carcasses.Count, PrimitiveType.Capsule, _meatMat, "Carcass");
            for (int i = 0; i < sim.carcasses.Count; i++)
            {
                var c = sim.carcasses[i];
                float k = Mathf.Sqrt(Mathf.Clamp01(c.kg / Mathf.Max(1e-3f, c.startKg)));
                float len = c.form.plan.length * Mathf.Max(0.3f, k), rad = c.form.plan.radius * Mathf.Max(0.3f, k);
                var t = _meat[i].transform;
                t.position = sim.world.At(c.pos, rad * 0.8f);
                t.rotation = Quaternion.Euler(90f, c.id * 47f, 0f);
                t.localScale = new Vector3(rad * 2f, len * 0.5f, rad * 1.6f);
            }
        }

        void Fill(List<GameObject> list, int count, PrimitiveType type, Material mat, string name)
        {
            while (list.Count < count)
            {
                var go = GameObject.CreatePrimitive(type);
                go.name = name;
                go.hideFlags = HideFlags.DontSave;
                Object.DestroyImmediate(go.GetComponent<Collider>());
                go.GetComponent<MeshRenderer>().sharedMaterial = mat;
                go.transform.SetParent(_root, false);
                list.Add(go);
            }
            for (int i = 0; i < list.Count; i++) list[i].SetActive(i < count);
        }

        public void Clear()
        {
            if (_root != null) Kill(_root.gameObject);
            Kill(_meatMat);
        }

        static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o);
        }
    }
}
