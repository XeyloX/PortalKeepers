using UnityEngine;
using UnityEngine.AI;

public class CompanionFollow : MonoBehaviour
{
    [SerializeField] private Transform target;
    [SerializeField] private float updateRate = 0.2f; 

    private float timer = 0f;
    private NavMeshAgent agent;
    
    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
    }
    
    // Update is called once per frame
    void Update()
    {
        if (target == null)
            return;
        timer += Time.deltaTime;
        if (timer >= updateRate)
        {
            if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
            {
                agent.SetDestination(target.position);
            }
            timer = 0f;
        }
    }

    public void SetTarget(Transform newTarget)
    {
        target = newTarget;
        timer = 0f;
    }
    
}
