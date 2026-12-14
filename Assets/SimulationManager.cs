using UnityEngine;
using System.Collections.Generic;

public class SimulationManager : MonoBehaviour
{
    [Header("Включение режимов")]
    public bool enableLoseImmunity = false;
    public bool enablePublicPlace = false;
    [Tooltip("Каждый человечек изолируется в своем личном поле")]
    public bool enableQuarantineGrid = false;

    [Header("Настройки очага заражения")]
    public bool infectOnlyOneCenter = true; 
    [Min(1)] public int outbreakSize = 5;

    [Header("Настройки (PublicPlace)")]
    public Vector3 schoolPosition = new Vector3(0f, 0f, 0f); 
    [Tooltip("Радиус школы.")]
    public float schoolVisualRadius = 1.5f; 

    [Header("Настройки популяции")]
    [SerializeField] public GameObject personPrefab;
    [SerializeField] public int populationSize = 100;
    
    [Header("Настройки вируса")]
    [SerializeField] public float infectionRadius = 1.0f; 
    [SerializeField] public float infectionChance = 0.3f; 
    [SerializeField] public float checkInterval = 0.5f;   
    
    [Header("Начало эпидемии (Для обычного режима)")]
    [Range(0f, 100f)]
    [SerializeField] private float initialInfectedPercentage = 20f; 

    private List<Person> allPeople = new List<Person>();
    private float timer;

    void Start()
    {
        float camHeight = Camera.main != null ? Camera.main.orthographicSize : 4.5f;
        float camWidth = Camera.main != null ? camHeight * Camera.main.aspect : 8f;
        
        float totalWidth = (camWidth - 0.5f) * 2f;
        float totalHeight = (camHeight - 0.5f) * 2f;

        int columns = Mathf.CeilToInt(Mathf.Sqrt(populationSize));
        int rows = Mathf.CeilToInt((float)populationSize / columns);

        float cellWidth = totalWidth / columns;
        float cellHeight = totalHeight / rows;

        for (int i = 0; i < populationSize; i++)
        {
            Vector3 spawnPos;

            if (enableQuarantineGrid)
            {
                int col = i % columns;
                int row = i / columns;
                float x = -camWidth + 0.5f + (col * cellWidth) + (cellWidth / 2f);
                float y = -camHeight + 0.5f + (row * cellHeight) + (cellHeight / 2f);
                spawnPos = new Vector3(x, y, 0f);
            }
            else
            {
                spawnPos = new Vector3(Random.Range(-camWidth + 0.5f, camWidth - 0.5f), Random.Range(-camHeight + 0.5f, camHeight - 0.5f), 0);
            }

            GameObject newPersonObj = Instantiate(personPrefab, spawnPos, Quaternion.identity);
            Person person = newPersonObj.GetComponent<Person>();
            
            if (person != null)
            {
                allPeople.Add(person);
                
                if (enableQuarantineGrid)
                {
                    int col = i % columns;
                    int row = i / columns;
                    float cellMinX = -camWidth + 0.5f + (col * cellWidth);
                    float cellMaxX = cellMinX + cellWidth;
                    float cellMinY = -camHeight + 0.5f + (row * cellHeight);
                    float cellMaxY = cellMinY + cellHeight;
                    
                    person.SetQuarantineBoundaries(cellMinX, cellMaxX, cellMinY, cellMaxY);
                }
            }
        }

        if (infectOnlyOneCenter) StartCentralOutbreak(columns, rows);
        else StartRandomOutbreak();
    }

    void StartCentralOutbreak(int columns, int rows)
    {
        if (allPeople.Count == 0) return;

        int centerColumn = columns / 2;
        int centerRow = rows / 2;
        int centerIndex = centerRow * columns + centerColumn;
        if (centerIndex >= allPeople.Count) centerIndex = allPeople.Count / 2;

        Person centerPerson = allPeople[centerIndex];

        allPeople.Sort((a, b) => 
        {
            float distA = Vector2.Distance(centerPerson.transform.position, a.transform.position);
            float distB = Vector2.Distance(centerPerson.transform.position, b.transform.position);
            return distA.CompareTo(distB);
        });

        int targetToInfect = Mathf.Min(outbreakSize, allPeople.Count);
        for (int i = 0; i < targetToInfect; i++)
        {
            allPeople[i].Infect();
        }
    }

    void StartRandomOutbreak()
    {
        int targetInfectedCount = Mathf.RoundToInt(populationSize * (initialInfectedPercentage / 100f));
        if (targetInfectedCount > allPeople.Count) targetInfectedCount = allPeople.Count;

        List<int> indices = new List<int>();
        for (int i = 0; i < allPeople.Count; i++) indices.Add(i);

        for (int i = 0; i < indices.Count; i++)
        {
            int temp = indices[i];
            int randomIndex = Random.Range(i, indices.Count);
            indices[i] = indices[randomIndex];
            indices[randomIndex] = temp;
        }

        for (int i = 0; i < targetInfectedCount; i++)
        {
            allPeople[indices[i]].Infect();
        }
    }

    void Update()
    {
        timer += Time.deltaTime;
        if (timer >= checkInterval)
        {
            timer = 0f;
            CheckInfections();
        }
    }

    void CheckInfections()
    {
        List<Person> infectedList = new List<Person>();
        List<Person> healthyList = new List<Person>();

        foreach (var p in allPeople)
        {
            if (p == null) continue;
            if (p.isInfected && !p.isRecovered) infectedList.Add(p);
            else if (!p.isInfected && !p.isRecovered) healthyList.Add(p);
        }

        foreach (var infected in infectedList)
        {
            // Используем радиус напрямую из SimulationManager
            float currentRadius = infectionRadius;

            foreach (var healthy in healthyList)
            {
                float distance = Vector2.Distance(infected.transform.position, healthy.transform.position);
                if (distance <= currentRadius)
                {
                    if (Random.value <= infectionChance)
                    {
                        healthy.Infect();
                    }
                }
            }
        }
    }

    void OnDrawGizmos()
    {
        if (enablePublicPlace)
        {
            Gizmos.color = new Color(1f, 0f, 0f, 0.4f); 
            Gizmos.DrawWireSphere(schoolPosition, schoolVisualRadius);
            
            Gizmos.color = Color.red;
            Gizmos.DrawSphere(schoolPosition, 0.15f);
        }
    }
}