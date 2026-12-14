using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;
using System.IO;

public class ImageEpidemicChart : MonoBehaviour
{
    [Header("Настройки UI и фонда")]
    public CanvasGroup uiCanvasGroup;      
    public RectTransform chartAreaRect;     

    [Header("Выбор отображаемых графиков")]
    public bool drawHealthy = true;
    public bool drawInfected = true;
    public bool drawRecovered = true;

    [Header("Контейнеры для линий SIR")]
    public RectTransform healthyContainer;    
    public RectTransform infectedContainer;   
    public RectTransform recoveredContainer;  

    [Header("Параметры графики")]
    public float lineWidth = 3f;           

    [Header("Сглаживание линий (Окно фильтра)")]
    [Range(1, 50)]
    public int smoothingWindow = 15;       

    [Header("Настройки Датасета")]
    [SerializeField] private float saveInterval = 1.0f;               
    [SerializeField] private float maxSimulationTime = 100.0f; 

    private List<float> healthyHistory = new List<float>();
    private List<float> infectedHistory = new List<float>();
    private List<float> recoveredHistory = new List<float>();
    private List<float> timeHistory = new List<float>(); 

    private List<float> tableHealthy = new List<float>();
    private List<float> tableInfected = new List<float>();
    private List<float> tableRecovered = new List<float>();
    private List<float> tableTime = new List<float>();

    private SimulationManager simManager;
    private bool isGraphDrawn = false;
    private int totalPopulation = 100;
    private float simulationTimer = 0f;
    private float datasetTimer = 0f;
    private string finalFileName = "epidemic_table.csv";

    void Start()
    {
        simManager = Object.FindFirstObjectByType<SimulationManager>();
        
        if (chartAreaRect == null) chartAreaRect = GetComponent<RectTransform>();
        if (uiCanvasGroup == null) uiCanvasGroup = GetComponentInParent<CanvasGroup>();
        
        if (simManager != null)
        {
            totalPopulation = simManager.populationSize;
            
            List<string> activeModes = new List<string>();
            if (simManager.enableLoseImmunity) activeModes.Add("immunity");
            if (simManager.enablePublicPlace) activeModes.Add("school");
            if (simManager.enableQuarantineGrid) activeModes.Add("quarantinebox");
            
            string modeName = activeModes.Count > 0 ? string.Join("_", activeModes.ToArray()) : "base";
            finalFileName = "epidemic_" + modeName + "_table.csv";
        }

        isGraphDrawn = false; 
        ClearAllHistories();
        RecordTablePoint(0f);
    }

    void FixedUpdate()
    {
        if (isGraphDrawn || simManager == null) return;

        simulationTimer += Time.fixedDeltaTime;
        datasetTimer += Time.fixedDeltaTime;

        int currentHealthy = 0;
        int currentInfected = 0;
        int currentRecovered = 0;

        Person[] allPeople = Object.FindObjectsByType<Person>(FindObjectsSortMode.None);
        foreach (var person in allPeople)
        {
            if (person.isRecovered) currentRecovered++;
            else if (person.isInfected) currentInfected++;
            else currentHealthy++;
        }

        healthyHistory.Add(currentHealthy);
        infectedHistory.Add(currentInfected);
        recoveredHistory.Add(currentRecovered);
        timeHistory.Add(simulationTimer);

        if (datasetTimer >= saveInterval)
        {
            datasetTimer = 0f;
            tableHealthy.Add(currentHealthy);
            tableInfected.Add(currentInfected);
            tableRecovered.Add(currentRecovered);
            tableTime.Add(simulationTimer);
        }

        bool isCyclicActive = simManager.enableLoseImmunity || simManager.enablePublicPlace;
        bool timeOut = simulationTimer >= maxSimulationTime;
        bool virusDied = !isCyclicActive && (currentInfected == 0 && infectedHistory.Count > 30);

        if (virusDied || timeOut)
        {
            isGraphDrawn = true; 

            tableHealthy.Add(currentHealthy);
            tableInfected.Add(currentInfected);
            tableRecovered.Add(currentRecovered);
            tableTime.Add(simulationTimer);

            SaveDatasetForGoogleSheets(); 
            DrawSIRGraph();
        }
    }

    void RecordTablePoint(float time)
    {
        int h = 0, i = 0, r = 0;
        Person[] allPeople = Object.FindObjectsByType<Person>(FindObjectsSortMode.None);
        foreach (var person in allPeople)
        {
            if (person.isRecovered) r++;
            else if (person.isInfected) i++;
            else h++;
        }
        tableHealthy.Add(h);
        tableInfected.Add(i);
        tableRecovered.Add(r);
        tableTime.Add(time);
    }

    void SaveDatasetForGoogleSheets()
    {
        string path = Path.Combine(Application.dataPath, "../" + finalFileName);

        try
        {
            using (StreamWriter writer = new StreamWriter(path))
            {
                writer.WriteLine("Time (seconds),Susceptible (S),Infected (I),Recovered (R)");

                for (int i = 0; i < tableTime.Count; i++)
                {
                    string line = string.Format("{0:F1},{1},{2},{3}", 
                        tableTime[i],       
                        tableHealthy[i],    
                        tableInfected[i],   
                        tableRecovered[i]   
                    );
                    writer.WriteLine(line);
                }
            }
            Debug.Log("[DATASET] " + Path.GetFullPath(path));
        }
        catch (IOException ex)
        {
            Debug.LogError("[DATASET ERROR] " + ex.Message);
        }
    }

    void ClearAllHistories()
    {
        healthyHistory.Clear(); infectedHistory.Clear(); recoveredHistory.Clear(); timeHistory.Clear();
        tableHealthy.Clear(); tableInfected.Clear(); tableRecovered.Clear(); tableTime.Clear();
    }

    void DrawSIRGraph()
    {
        isGraphDrawn = true;
        Time.timeScale = 0f; 

        List<float> smoothedHealthy = SmoothData(healthyHistory, smoothingWindow);
        List<float> smoothedInfected = SmoothData(infectedHistory, smoothingWindow);
        List<float> smoothedRecovered = SmoothData(recoveredHistory, smoothingWindow);

        int totalPoints = smoothedHealthy.Count;

        if (healthyContainer != null) foreach (Transform child in healthyContainer) Destroy(child.gameObject);
        if (infectedContainer != null) foreach (Transform child in infectedContainer) Destroy(child.gameObject);
        if (recoveredContainer != null) foreach (Transform child in recoveredContainer) Destroy(child.gameObject);

        if (totalPoints < 2) return;

        int step = Mathf.Max(1, totalPoints / 100); 
        int previousIndex = 0;

        for (int i = step; i < totalPoints; i += step)
        {
            if (i + step >= totalPoints) i = totalPoints - 1;

            if (drawHealthy)
            {
                Vector2 hA = CalculateNormalizedPoint(previousIndex, smoothedHealthy[previousIndex], totalPoints);
                Vector2 hB = CalculateNormalizedPoint(i, smoothedHealthy[i], totalPoints);
                CreateNormalizedLine(healthyContainer, hA, hB, Color.blue);
            }

            if (drawInfected)
            {
                Vector2 iA = CalculateNormalizedPoint(previousIndex, smoothedInfected[previousIndex], totalPoints);
                Vector2 iB = CalculateNormalizedPoint(i, smoothedInfected[i], totalPoints);
                CreateNormalizedLine(infectedContainer, iA, iB, new Color(1f, 0.5f, 0f)); 
            }

            if (drawRecovered)
            {
                Vector2 rA = CalculateNormalizedPoint(previousIndex, smoothedRecovered[previousIndex], totalPoints);
                Vector2 rB = CalculateNormalizedPoint(i, smoothedRecovered[i], totalPoints);
                CreateNormalizedLine(recoveredContainer, rA, rB, Color.green);
            }

            previousIndex = i;
            if (i == totalPoints - 1) break;
        }

        if (uiCanvasGroup != null)
        {
            uiCanvasGroup.alpha = 1f;
            uiCanvasGroup.interactable = true;
            uiCanvasGroup.blocksRaycasts = true;
        }
    }

    List<float> SmoothData(List<float> data, int windowSize)
    {
        List<float> result = new List<float>();
        for (int i = 0; i < data.Count; i++)
        {
            float sum = 0f;
            int count = 0;
            for (int j = -windowSize; j <= windowSize; j++)
            {
                int index = i + j;
                if (index >= 0 && index < data.Count)
                {
                    sum += data[index];
                    count++;
                }
            }
            result.Add(sum / count);
        }
        return result;
    }

    Vector2 CalculateNormalizedPoint(float timeStep, float peopleCount, float maxTime)
    {
        float xNorm = timeStep / maxTime;
        float yNorm = peopleCount / totalPopulation; 
        return new Vector2(xNorm, yNorm);
    }

    void CreateNormalizedLine(RectTransform container, Vector2 normA, Vector2 normB, Color color)
    {
        if (container == null) return;

        GameObject go = new GameObject("ChartSegment", typeof(Image));
        go.transform.SetParent(container, false);

        Image image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;

        RectTransform rectTransform = go.GetComponent<RectTransform>();

        float containerWidth = chartAreaRect.rect.width;
        float containerHeight = chartAreaRect.rect.height;

        Vector2 pixelA = new Vector2(normA.x * containerWidth, normA.y * containerHeight);
        Vector2 pixelB = new Vector2(normB.x * containerWidth, normB.y * containerHeight);

        rectTransform.anchorMin = Vector2.zero;
        rectTransform.anchorMax = Vector2.zero;
        rectTransform.pivot = new Vector2(0, 0.5f);

        Vector2 dir = pixelB - pixelA;
        float distance = dir.magnitude;
        if (distance < 0.001f) return;

        rectTransform.anchoredPosition = pixelA;
        rectTransform.sizeDelta = new Vector2(distance, lineWidth);
        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
        rectTransform.rotation = Quaternion.Euler(0, 0, angle);
    }
}