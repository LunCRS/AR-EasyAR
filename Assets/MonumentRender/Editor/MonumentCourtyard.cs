using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace MonumentRender.Editor
{
    internal static partial class MonumentModuleBuilder
    {
        private static void AddCourtyardDetails(Transform root, Material[] m, int seed, int kind, bool pilot)
        {
            var obstacles = new List<Bounds>();
            var walls = new List<Transform>();
            float floor = pilot ? .045f : .30f;
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
            {
                Bounds bounds = renderer.bounds;
                if (bounds.max.y > floor*root.localScale.y+.04f && bounds.min.y < .85f)
                    obstacles.Add(bounds);
                var t = renderer.transform;
                if (!pilot && t.localScale.x > .48f && t.localScale.y > .48f &&
                    t.localScale.z > .22f && t.localRotation == Quaternion.identity &&
                    AssetDatabase.GetAssetPath(t.GetComponent<MeshFilter>().sharedMesh).EndsWith("/BeveledBlock.obj"))
                    walls.Add(t);
            }
            // Sample a short continuous route through the least obstructed adjacent grid cells.
            int lane = 3;
            var rng = new System.Random(unchecked(seed + kind*971));
            var occupied = new HashSet<Vector2Int>();
            var mesh = AssetDatabase.LoadAssetAtPath<GameObject>(MonumentRenderWindow.FindRoot()+"/Models/BeveledBlock.obj")
                .GetComponentInChildren<MeshFilter>().sharedMesh;
            float Axis(int i) => (i-3)*.38f;
            float Cost(int col,int row)
            {
                var probe = new Bounds(root.TransformPoint(new Vector3(Axis(col),floor+.08f,Axis(row))),
                    Vector3.Scale(root.localScale,new Vector3(.31f,.13f,.31f)));
                float cost=0;
                foreach(var bounds in obstacles) if(bounds.Intersects(probe)) cost++;
                return cost;
            }
            void Pave(int col,int row)
            {
                if (!occupied.Add(new Vector2Int(col,row))) return;
                for(int half=0;half<2;half++)
                {
                    var slab=Part(root,"Courtyard flagstone",PrimitiveType.Cube,
                        new Vector3(Axis(col)+(half-.5f)*.174f,floor+.013f,Axis(row)),
                        new Vector3(.162f,.042f,.351f),m[rng.Next(4)==0?4:2]);
                    slab.GetComponent<MeshFilter>().sharedMesh=mesh;
                }
            }
            for(int row=0;row<7;row++)
            {
                int next=lane;
                float best=float.PositiveInfinity;
                for(int col=Mathf.Max(0,lane-1);col<=Mathf.Min(6,lane+1);col++)
                {
                    float score=Cost(col,row)*3+Cost(col,Mathf.Min(6,row+1))+
                        (float)rng.NextDouble()*.8f+Mathf.Abs(col-lane)*.25f;
                    if(score<best){best=score;next=col;}
                }
                Pave(lane,row);
                lane=next;
                Pave(lane,row);
                if(row==3)
                    for(int branch=lane+1;branch<7 && Cost(branch,row)==0;branch++) Pave(branch,row);
            }
            // A curved shelter on an open edge gives each courtyard a human-scale landmark.
            int edge=Cost(0,0)<=Cost(6,0)?0:6;
            int openRow=0;
            for(int row=1;row<7;row++) if(Cost(edge,row)<Cost(edge,openRow)) openRow=row;
            float x=Axis(edge), z=Axis(openRow);
            float rise=.31f+(kind%4)*.052f;
            for(int side=-1;side<=1;side+=2)
                Rod(root,"Canopy stem",new Vector3(x+side*.13f,floor,z),
                    new Vector3(x+side*.105f,floor+rise,z),.043f,m[2]);
            Part(root,"Lenticular canopy",PrimitiveType.Sphere,new Vector3(x,floor+rise+.036f,z),
                new Vector3(.41f,.115f,.31f),m[1]);
            foreach(var wall in walls)
            {
                // Use the side elevation so existing front doors and windows stay legible.
                Vector3 size=wall.localScale, p=wall.localPosition;
                float side=p.x>0?-1:1;
                // A projecting scalloped hood follows the width of this elevation.
                float hoodWidth = Mathf.Min(size.z * .82f, .85f);
                var hood = Part(root, "Shell hood", PrimitiveType.Sphere,
                    p + new Vector3(side * size.x * .49f, size.y * .32f, 0),
                    new Vector3(.19f, .12f, hoodWidth), m[1]);
                hood.localRotation = Quaternion.Euler(0, 0, side * 14f);
                for(int j=-1;j<=1;j++)
                    Part(root,"Ceramic relief",PrimitiveType.Sphere,
                        p+new Vector3(side*size.x*.5f,size.y*.16f,j*size.z*.23f),
                        new Vector3(.046f,size.y*.21f,size.z*.15f),m[4]);
            }
        }
    }
}
