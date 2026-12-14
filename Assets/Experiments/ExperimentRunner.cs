using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public class ExperimentRunner : MonoBehaviour
{
    [System.Serializable]
    public class ParamAxis
    {
        [Tooltip("Имя параметра (попадёт в заголовок столбца xlsx)")]
        public string name;
        [Tooltip("Граничные значения, которые будут перебираться рекурсивно")]
        public float[] values;
    }

    [Header("Сетка параметров (минимум/максимум — граничные значения)")]
    public ParamAxis[] axes =
    {
        new ParamAxis { name = "infectionRadius",  values = new float[] { 0.5f, 1.0f, 2.0f } },
        new ParamAxis { name = "infectionChance",  values = new float[] { 0.1f, 0.3f, 0.6f } },
        new ParamAxis { name = "recoveryTime",     values = new float[] { 5f, 10f, 20f } },
        new ParamAxis { name = "immunityTime",     values = new float[] { 0f, 5f, 10f } },   // 0 = режим LoseImmunity выключен
        new ParamAxis { name = "speed",            values = new float[] { 3f, 6f } },
    };

    [Header("Параметры симуляции")]
    public int populationSize = 100;
    public int initialInfected = 5;
    public float simulationTime = 200f;
    public float checkInterval = 0.5f;
    public float sampleInterval = 1f;
    public float simDt = 0.1f;

    //[Header("Воспроизводимость")]
    private int baseSeed = 12345;

    [Header("Экспорт")]
    public string fileName = "sirs_experiments.xlsx";
    [Tooltip("Пусто — Application.persistentDataPath")]
    public string exportFolder = "";
    public bool includeTimeSeriesSheet = true;
    private bool runOnStart = true;
    enum State { S, I, R }

    struct Agent
    {
        public Vector2 pos, dir;
        public State state;
        public float changeDirTimer;
        public float stateTimer;
        public float eventTime;
    }

    List<string> resultHeader;
    List<List<object>> resultRows = new List<List<object>>();
    List<List<object>> seriesRows = new List<List<object>>();
    int runIndex = 0;

    void Start()
    {
        if (runOnStart) StartExperiments();
    }

    public void StartExperiments()
    {
        StopAllCoroutines();
        resultRows.Clear();
        seriesRows.Clear();
        runIndex = 0;
        StartCoroutine(RunAll());
    }

    IEnumerator RunAll()
    {
        var activeAxes = new List<ParamAxis>();
        foreach (var a in axes)
            if (a != null && a.values != null && a.values.Length > 0)
                activeAxes.Add(a);

        if (activeAxes.Count == 0)
        {
            Debug.LogError("[ExperimentRunner] Ни одна ось не задана.");
            yield break;
        }
        var combos = new List<Dictionary<string, float>>();
        BuildCombos(0, new Dictionary<string, float>(), activeAxes, combos);

        Debug.Log($"[ExperimentRunner] Запуск {combos.Count} комбинаций...");
        resultHeader = new List<string>
        {
            "run", "seed", "populationSize", "initialInfected", "simDuration"
        };
        foreach (var a in activeAxes) resultHeader.Add(a.name);
        resultHeader.AddRange(new[]
        {
            "finalS", "finalI", "finalR", "peakI", "peakTime",
            "beta(1/s)", "gamma(1/s)", "delta(1/s)", "rmse", "r2", "fitIterations", "converged"
        });

        foreach (var combo in combos)
        {
            RunExperiment(combo);
            runIndex++;
            if (runIndex % 10 == 0)
                Debug.Log($"[ExperimentRunner] Прогон {runIndex}/{combos.Count}");
            yield return null;
        }

        string folder = string.IsNullOrEmpty(exportFolder) ? Application.persistentDataPath : exportFolder;
        string path = Path.Combine(folder, fileName);

        var sheets = new List<XlsxExporter.Sheet>
        {
            new XlsxExporter.Sheet { name = "Results", header = resultHeader, rows = resultRows }
        };
        if (includeTimeSeriesSheet)
        {
            sheets.Add(new XlsxExporter.Sheet
            {
                name = "Series",
                header = new List<string> { "run", "t", "S", "I", "R" },
                rows = seriesRows
            });
        }

        XlsxExporter.Export(path, sheets);
        Debug.Log($"[ExperimentRunner] Готово. {resultRows.Count} строк. Файл: {path}");
    }

    void BuildCombos(int axisIndex, Dictionary<string, float> current,
                     List<ParamAxis> activeAxes, List<Dictionary<string, float>> output)
    {
        if (axisIndex == activeAxes.Count)
        {
            output.Add(new Dictionary<string, float>(current));
            return;
        }

        ParamAxis axis = activeAxes[axisIndex];
        foreach (float v in axis.values)
        {
            current[axis.name] = v;                   
            BuildCombos(axisIndex + 1, current, activeAxes, output); 
        }
        current.Remove(axis.name);                     
    }

    void RunExperiment(Dictionary<string, float> p)
    {
        float radius   = Get(p, "infectionRadius", 1.0f);
        float chance   = Get(p, "infectionChance", 0.3f);
        float recovery = Get(p, "recoveryTime", 10f);
        float immunity = Get(p, "immunityTime", 0f);
        float speed    = Get(p, "speed", 3f);

        int seed = baseSeed + runIndex;
        var rng = new System.Random(seed);
        float camH, camW;
        if (Camera.main != null)
        {
            camH = Camera.main.orthographicSize;
            camW = camH * Camera.main.aspect;
        }
        else { camH = 4.5f; camW = 8f; }
        float minX = -camW + 0.5f, maxX = camW - 0.5f;
        float minY = -camH + 0.5f, maxY = camH - 0.5f;
        var agents = new Agent[populationSize];
        for (int i = 0; i < populationSize; i++)
        {
            agents[i].pos = new Vector2(
                minX + (float)rng.NextDouble() * (maxX - minX),
                minY + (float)rng.NextDouble() * (maxY - minY));
            agents[i].state = State.S;
            agents[i].changeDirTimer = NextDirTimer(rng);
            RandomizeDirection(ref agents[i], rng);
        }
        var idx = new List<int>(populationSize);
        for (int i = 0; i < populationSize; i++) idx.Add(i);
        var center = new Vector2(0f, 0f);
        idx.Sort((a, b) =>
            Vector2.SqrMagnitude(agents[a].pos - center)
                .CompareTo(Vector2.SqrMagnitude(agents[b].pos - center)));
        for (int k = 0; k < Mathf.Min(initialInfected, populationSize); k++)
        {
            agents[idx[k]].state = State.I;
            agents[idx[k]].eventTime = recovery;
        }
        var tList = new List<float>();
        var sList = new List<float>();
        var iList = new List<float>();
        var rList = new List<float>();

        int iCount = Mathf.Min(initialInfected, populationSize);
        int rCount = 0;
        float time = 0f, infectionTimer = 0f, sampleTimer = 0f;
        int peakI = iCount;
        float peakTime = 0f;

        tList.Add(0f);
        sList.Add(populationSize - iCount);
        iList.Add(iCount);
        rList.Add(0f);
        while (time < simulationTime)
        {
            time += simDt;
            infectionTimer += simDt;
            sampleTimer += simDt;
            for (int a = 0; a < populationSize; a++)
            {
                Agent ag = agents[a];
                ag.pos += ag.dir * speed * simDt;
                ag.changeDirTimer -= simDt;
                if (ag.changeDirTimer <= 0f) RandomizeDirection(ref ag, rng);
                if (ag.pos.x < minX) { ag.pos.x = minX; ag.dir.x = -ag.dir.x; }
                if (ag.pos.x > maxX) { ag.pos.x = maxX; ag.dir.x = -ag.dir.x; }
                if (ag.pos.y < minY) { ag.pos.y = minY; ag.dir.y = -ag.dir.y; }
                if (ag.pos.y > maxY) { ag.pos.y = maxY; ag.dir.y = -ag.dir.y; }
                agents[a] = ag;
            }
            if (infectionTimer >= checkInterval)
            {
                infectionTimer = 0f;
                for (int a = 0; a < populationSize; a++)
                {
                    if (agents[a].state != State.I) continue;
                    for (int b = 0; b < populationSize; b++)
                    {
                        if (agents[b].state != State.S) continue;
                        if (Vector2.Distance(agents[a].pos, agents[b].pos) <= radius)
                        {
                            if (rng.NextDouble() < chance)
                            {
                                agents[b].state = State.I;
                                agents[b].eventTime = recovery;
                                iCount++;
                            }
                        }
                    }
                }
            }
            for (int a = 0; a < populationSize; a++)
            {
                Agent ag = agents[a];
                if (ag.state == State.I)
                {
                    ag.stateTimer += simDt;
                    if (ag.stateTimer >= ag.eventTime)
                    {
                        ag.state = State.R;
                        ag.stateTimer = 0f;
                        ag.eventTime = immunity;
                        iCount--; rCount++;
                    }
                }
                else if (ag.state == State.R && immunity > 0f)
                {
                    ag.stateTimer += simDt;
                    if (ag.stateTimer >= ag.eventTime)
                    {
                        ag.state = State.S;
                        ag.stateTimer = 0f;
                        rCount--;
                    }
                }
                agents[a] = ag;
            }

            if (iCount > peakI) { peakI = iCount; peakTime = time; }
            if (sampleTimer >= sampleInterval)
            {
                sampleTimer = 0f;
                tList.Add(time);
                sList.Add(populationSize - iCount - rCount);
                iList.Add(iCount);
                rList.Add(rCount);
            }
        }

        float simDuration = time;
        bool fitDelta = immunity > 0f;
        var fit = SirsFitter.Fit(
            tList.ToArray(), sList.ToArray(), iList.ToArray(), rList.ToArray(),
            fitDelta,
            beta0: Mathf.Max(chance, 0.01f),
            gamma0: 1.0 / Mathf.Max(recovery, 0.1f),
            delta0: immunity > 0f ? 1.0 / immunity : 0.05);
        var row = new List<object>
        {
            runIndex, seed, populationSize, initialInfected, Mathf.Round(simDuration * 100f) / 100f
        };
        foreach (var a in axes)
            if (a != null && a.values != null && a.values.Length > 0)
                row.Add(Get(p, a.name, float.NaN));
        row.AddRange(new object[]
        {
            populationSize - iCount - rCount, iCount, rCount,
            peakI, Mathf.Round(peakTime * 100f) / 100f,
            Round6(fit.beta), Round6(fit.gamma), Round6(fit.delta),
            Round6(fit.rmse), Round6(fit.r2), fit.iterations, fit.converged
        });
        resultRows.Add(row);
        if (includeTimeSeriesSheet)
        {
            for (int k = 0; k < tList.Count; k++)
            {
                seriesRows.Add(new List<object>
                {
                    runIndex,
                    Mathf.Round(tList[k] * 100f) / 100f,
                    sList[k], iList[k], rList[k]
                });
            }
        }
    }
    static float Get(Dictionary<string, float> p, string name, float def)
    {
        return p.TryGetValue(name, out float v) ? v : def;
    }

    static double Round6(double v)
    {
        if (double.IsNaN(v) || double.IsInfinity(v)) return double.NaN;
        return System.Math.Round(v, 6);
    }

    static float NextDirTimer(System.Random rng)
    {
        return 0.5f + (float)rng.NextDouble();
    }

    static void RandomizeDirection(ref Agent ag, System.Random rng)
    {
        float angle = (float)(rng.NextDouble() * System.Math.PI * 2.0);
        ag.dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        ag.changeDirTimer = NextDirTimer(rng);
    }
}
