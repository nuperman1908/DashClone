using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DashClone.Game
{
    /// <summary>
    /// Lớp phủ vẽ bằng mesh (đường + tam giác, màu theo đỉnh) thay cho GL: GL trong endCameraRendering không ra hình
    /// dưới URP Render Graph. Gọi Clear, vẽ bằng Line/Fill/Tri rồi Apply; mỗi frame dựng lại.
    /// </summary>
    public sealed class OverlayMesh : IDisposable
    {
        readonly GameObject _go;
        readonly Mesh _mesh;
        readonly List<Vector3> _verts = new List<Vector3>(256);
        readonly List<Color> _colors = new List<Color>(256);
        readonly List<int> _tris = new List<int>(256);
        readonly List<int> _lines = new List<int>(256);
        Color _color = Color.white;

        public Color Color { set => _color = value; }

        public OverlayMesh(Transform parent, Material material, int sortingOrder, string name)
        {
            _go = new GameObject(name);
            _go.transform.SetParent(parent, false);
            _mesh = new Mesh { name = name };
            _mesh.MarkDynamic();
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var r = _go.AddComponent<MeshRenderer>();
            if (material != null) r.sharedMaterials = new[] { material, material }; // submesh 0: tam giác, 1: đường
            r.sortingOrder = sortingOrder;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            _go.SetActive(false);
        }

        public void SetActive(bool on)
        {
            if (_go.activeSelf != on) _go.SetActive(on);
        }

        public void Clear()
        {
            _verts.Clear();
            _colors.Clear();
            _tris.Clear();
            _lines.Clear();
        }

        int Vert(float x, float y)
        {
            _verts.Add(new Vector3(x, y, 0f));
            _colors.Add(_color);
            return _verts.Count - 1;
        }

        public void Line(float x0, float y0, float x1, float y1)
        {
            _lines.Add(Vert(x0, y0));
            _lines.Add(Vert(x1, y1));
        }

        public void Tri(float x0, float y0, float x1, float y1, float x2, float y2)
        {
            _tris.Add(Vert(x0, y0));
            _tris.Add(Vert(x1, y1));
            _tris.Add(Vert(x2, y2));
        }

        /// <summary>Hình chữ nhật đặc.</summary>
        public void Fill(float x0, float y0, float x1, float y1)
        {
            int a = Vert(x0, y0), b = Vert(x0, y1), c = Vert(x1, y1), d = Vert(x1, y0);
            _tris.Add(a); _tris.Add(b); _tris.Add(c);
            _tris.Add(a); _tris.Add(c); _tris.Add(d);
        }

        /// <summary>Viền 1px của hình chữ nhật.</summary>
        public void Rect(float x0, float y0, float x1, float y1)
        {
            Line(x0, y0, x1, y0);
            Line(x1, y0, x1, y1);
            Line(x1, y1, x0, y1);
            Line(x0, y1, x0, y0);
        }

        /// <summary>Viền dày <paramref name="t"/> (đơn vị thế giới) nằm trong hình chữ nhật.</summary>
        public void Frame(float x0, float y0, float x1, float y1, float t)
        {
            t = Mathf.Min(t, Mathf.Min(x1 - x0, y1 - y0) * 0.5f);
            Fill(x0, y0, x1, y0 + t);
            Fill(x0, y1 - t, x1, y1);
            Fill(x0, y0 + t, x0 + t, y1 - t);
            Fill(x1 - t, y0 + t, x1, y1 - t);
        }

        public void Apply()
        {
            _mesh.Clear();
            _mesh.SetVertices(_verts);
            _mesh.SetColors(_colors);
            _mesh.subMeshCount = 2;
            _mesh.SetIndices(_tris, MeshTopology.Triangles, 0);
            _mesh.SetIndices(_lines, MeshTopology.Lines, 1);
        }

        public void Dispose()
        {
            if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
            if (_go != null) UnityEngine.Object.Destroy(_go);
        }
    }
}
