using System.Collections.Generic;
using UnityEngine;

namespace MonumentRender
{
    public sealed class CapsuleResidentSpawner : MonoBehaviour
    {
        [SerializeField] private ResidentWaypoint spawnPoint;
        [SerializeField] private CapsuleResident prefab;
        [SerializeField] private Material capsuleMaterial;
        [SerializeField, Min(0)] private int population = 3;
        [SerializeField, Min(.1f)] private float spawnInterval = 2;
        private readonly List<CapsuleResident> residents = new List<CapsuleResident>();
        private readonly List<ResidentWaypoint> links = new List<ResidentWaypoint>();
        private float nextSpawn;

        private void Update()
        {
            if (Time.time < nextSpawn) return;
            nextSpawn = Time.time + spawnInterval;
            residents.RemoveAll(resident => !resident);
            if (!spawnPoint || !spawnPoint.isActiveAndEnabled || residents.Count >= population) return;
            spawnPoint.CollectLinks(links);
            if (links.Count == 0) return;
            CapsuleResident resident;
            if (prefab)
                resident = Instantiate(prefab, spawnPoint.transform.position, spawnPoint.transform.rotation);
            else
            {
                var capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                capsule.name = "Capsule Resident";
                capsule.transform.SetPositionAndRotation(spawnPoint.transform.position + spawnPoint.transform.up * .15f, spawnPoint.transform.rotation);
                capsule.transform.localScale = new Vector3(.13f, .15f, .13f);
                capsule.GetComponent<Collider>().enabled = false;
                if (capsuleMaterial) capsule.GetComponent<Renderer>().sharedMaterial = capsuleMaterial;
                resident = capsule.AddComponent<CapsuleResident>();
            }
            resident.Initialize(spawnPoint);
            residents.Add(resident);
        }

        private void OnDestroy()
        {
            foreach (var resident in residents) if (resident) Destroy(resident.gameObject);
        }
    }
}
