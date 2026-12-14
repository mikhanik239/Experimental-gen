using UnityEngine;

public class Person : MonoBehaviour
{
    public bool isInfected = false;
    public bool isRecovered = false; 
    public float speed = 3f;

    [Header("Ссылки")]
    [SerializeField] public GameObject radiusVisual; 
    [SerializeField] private Vector2 direction;
    [SerializeField] private float changeDirTimer;
    [SerializeField] private SpriteRenderer spriteRenderer;
    
    [SerializeField] private float minX, maxX, minY, maxY;

    [Header("Настройки времени болезни")]
    [SerializeField] private float minTimeToRecover = 2f;
    [SerializeField] private float maxTimeToRecover = 4f;

    [Header("Настройки режима LoseImmunity")]
    [SerializeField] private float minImmunityTime = 5f;  
    [SerializeField] private float maxImmunityTime = 10f; 

    [Header("Настройки PublicPlace")]
    [SerializeField] private float minTimeBetweenSchool = 4f;  
    [SerializeField] private float maxTimeBetweenSchool = 12f; 
    [SerializeField] private float schoolDuration = 0.4f;      
    [SerializeField] private float schoolRadius = 0.5f; 

    private float recoveryTimer = 0f;
    private float timeToRecover;
    
    private float immunityTimer = 0f;
    private float timeToLoseImmunity;

    private float schoolDecisionTimer;
    private float currentSchoolStayTimer;
    private bool isHeadingToSchool = false;
    private bool isInsideSchool = false;
    private Vector2 savedDirectionBeforeSchool;

    private SimulationManager simManager;
    
    private bool hasCustomQuarantineBoundaries = false;
    private float quarantineMinX, quarantineMaxX, quarantineMinY, quarantineMaxY;
    private float globalMinX, globalMaxX, globalMinY, globalMaxY;

    void Start()
    {
        spriteRenderer = GetComponent<SpriteRenderer>();
        simManager = Object.FindFirstObjectByType<SimulationManager>();
        
        timeToRecover = Random.Range(minTimeToRecover, maxTimeToRecover); 
        timeToLoseImmunity = Random.Range(minImmunityTime, maxImmunityTime);
        
        schoolDecisionTimer = Random.Range(1f, minTimeBetweenSchool);

        UpdateRadiusVisualScale();

        if (Camera.main != null)
        {
            float camHeight = Camera.main.orthographicSize;
            float camWidth = camHeight * Camera.main.aspect;
            globalMinX = -camWidth + 0.5f; globalMaxX = camWidth - 0.5f;
            globalMinY = -camHeight + 0.5f; globalMaxY = camHeight - 0.5f;
        }
        else
        {
            globalMinX = -8f; globalMaxX = 8f; globalMinY = -4.5f; globalMaxY = 4.5f;
        }

        if (!hasCustomQuarantineBoundaries)
        {
            ResetToGlobalBoundaries();
        }

        ChangeDirection();
        UpdateVisuals();
    }

    public void UpdateRadiusVisualScale()
    {
        if (simManager != null && radiusVisual != null)
        {
            float scale = simManager.infectionRadius * 2f;
            radiusVisual.transform.localScale = new Vector3(scale, scale, 1f);
        }
    }

    public void SetQuarantineBoundaries(float mX, float max_X, float mY, float max_Y)
    {
        quarantineMinX = mX;
        quarantineMaxX = max_X;
        quarantineMinY = mY;
        quarantineMaxY = max_Y;
        hasCustomQuarantineBoundaries = true;

        ApplyQuarantineBoundaries();
    }

    void ApplyQuarantineBoundaries()
    {
        minX = quarantineMinX;
        maxX = quarantineMaxX;
        minY = quarantineMinY;
        maxY = quarantineMaxY;
    }

    void ResetToGlobalBoundaries()
    {
        minX = globalMinX;
        maxX = globalMaxX;
        minY = globalMinY;
        maxY = globalMaxY;
    }

    void Update()
    {
        UpdateRadiusVisualScale();

        if (isInsideSchool)
        {
            transform.Translate(direction * speed * 0.7f * Time.deltaTime);

            changeDirTimer -= Time.deltaTime;
            if (changeDirTimer <= 0) ChangeDirection();

            if (simManager != null && Vector2.Distance(transform.position, simManager.schoolPosition) > schoolRadius)
            {
                direction = ((Vector2)simManager.schoolPosition - (Vector2)transform.position).normalized;
            }
            
            currentSchoolStayTimer -= Time.deltaTime;
            if (currentSchoolStayTimer <= 0)
            {
                LeaveSchool();
            }
        }
        else if (isHeadingToSchool)
        {
            if (simManager != null)
            {
                Vector2 dirToSchool = ((Vector2)simManager.schoolPosition - (Vector2)transform.position).normalized;
                transform.Translate(dirToSchool * speed * Time.deltaTime);

                if (Vector2.Distance(transform.position, simManager.schoolPosition) <= schoolRadius)
                {
                    isHeadingToSchool = false;
                    isInsideSchool = true;
                    currentSchoolStayTimer = schoolDuration;
                    ChangeDirection(); 
                }
            }
        }
        else
        {
            transform.Translate(direction * speed * Time.deltaTime);

            changeDirTimer -= Time.deltaTime;
            if (changeDirTimer <= 0) ChangeDirection();

            CheckBoundaries();
        }

        if (simManager != null && simManager.enablePublicPlace)
        {
            if (!isHeadingToSchool && !isInsideSchool)
            {
                schoolDecisionTimer -= Time.deltaTime;
                if (schoolDecisionTimer <= 0)
                {
                    GoToSchool();
                }
            }
        }

        if (isInfected && !isRecovered)
        {
            recoveryTimer += Time.deltaTime;
            if (recoveryTimer >= timeToRecover)
            {
                Recover();
            }
        }

        if (isRecovered && !isInfected && simManager != null && simManager.enableLoseImmunity)
        {
            immunityTimer += Time.deltaTime;
            if (immunityTimer >= timeToLoseImmunity)
            {
                LoseImmunity();
            }
        }
    }

    void GoToSchool()
    {
        isHeadingToSchool = true;
        savedDirectionBeforeSchool = direction; 
        
        ResetToGlobalBoundaries();
    }

    void LeaveSchool()
    {
        isInsideSchool = false;
        direction = savedDirectionBeforeSchool; 
        changeDirTimer = Random.Range(1f, 2f);
        schoolDecisionTimer = Random.Range(minTimeBetweenSchool, maxTimeBetweenSchool); 

        if (simManager != null && simManager.enableQuarantineGrid && hasCustomQuarantineBoundaries)
        {
            ApplyQuarantineBoundaries();
            
            float targetX = quarantineMinX + (quarantineMaxX - quarantineMinX) / 2f;
            float targetY = quarantineMinY + (quarantineMaxY - quarantineMinY) / 2f;
            transform.position = new Vector3(targetX, targetY, 0f);
        }
    }

    void ChangeDirection()
    {
        float angle = Random.Range(0f, Mathf.PI * 2f);
        direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)).normalized;
        changeDirTimer = Random.Range(0.5f, 1.5f); 
    }
    
    public float GetRealInfectionRadius()
    {
        if (simManager != null) return simManager.infectionRadius;
        return 1f;
    }

    void CheckBoundaries()
    {
        Vector3 pos = transform.position;
        bool hitWall = false;

        if (pos.x < minX) { pos.x = minX; direction.x = -direction.x; hitWall = true; }
        if (pos.x > maxX) { pos.x = maxX; direction.x = -direction.x; hitWall = true; }
        if (pos.y < minY) { pos.y = minY; direction.y = -direction.y; hitWall = true; }
        if (pos.y > maxY) { pos.y = maxY; direction.y = -direction.y; hitWall = true; }

        if (hitWall)
        {
            transform.position = pos;
            changeDirTimer = Random.Range(0.5f, 1.5f); 
        }
    }

    public void Infect()
    {
        if (!isInfected && !isRecovered)
        {
            isInfected = true;
            recoveryTimer = 0f;
            timeToRecover = Random.Range(minTimeToRecover, maxTimeToRecover);
            UpdateVisuals();
        }
    }

    public void Recover()
    {
        isInfected = false;
        isRecovered = true;
        immunityTimer = 0f;
        timeToLoseImmunity = Random.Range(minImmunityTime, maxImmunityTime);
        UpdateVisuals();
    }

    public void LoseImmunity()
    {
        isRecovered = false;
        isInfected = false;
        UpdateVisuals();
    }

    void UpdateVisuals()
    {
        if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();
        
        if (isRecovered) spriteRenderer.color = Color.green; 
        else spriteRenderer.color = isInfected ? new Color(1f, 0.5f, 0f) : Color.white; 
        
        if (radiusVisual != null)
        {
            radiusVisual.SetActive(isInfected && !isRecovered);
        }
    }
}