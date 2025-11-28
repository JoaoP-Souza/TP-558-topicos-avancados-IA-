using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Sensors;

public class DroneAgent : Agent
{
    [Header("Configurações de Movimento")]
    public float moveSpeed = 5f;
    public float rotationSpeed = 100f;
    public float verticalSpeed = 4f;

    [Header("Objetos")]
    public Transform target;
    public LayerMask obstacleMask;

    private Rigidbody rb;
    private float lastDistanceToTarget;

    private int wallLayer;
    private int obstacleLayer;

    // ★ Anti-travamento
    private float noProgressTimer = 0f;
    private float lastProgressDistance = 0f;
    private const float noProgressLimit = 3f;
    private const float minImprovement = 0.02f;

    public override void Initialize()
    {
        rb = GetComponent<Rigidbody>();
        wallLayer = LayerMask.NameToLayer("Wall");
        obstacleLayer = LayerMask.NameToLayer("Obstacle");
    }

    public override void OnEpisodeBegin()
    {
        Debug.Log("EPISÓDIO INICIADO!");

        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        transform.position = new Vector3(33f, 12f, 26f);
        transform.rotation = Quaternion.identity;

        if (target != null)
        {
            lastDistanceToTarget = Vector3.Distance(transform.position, target.position);
            lastProgressDistance = lastDistanceToTarget;
        }

        noProgressTimer = 0f;
    }

    public override void CollectObservations(VectorSensor sensor)
    {
        Vector3 relative = target.position - transform.position;

        sensor.AddObservation(relative.normalized);
        sensor.AddObservation(Vector3.Distance(transform.position, target.position));

        sensor.AddObservation(transform.forward);
        sensor.AddObservation(rb.linearVelocity);
    }

    public override void OnActionReceived(ActionBuffers actions)
    {
        float move = Mathf.Clamp(actions.ContinuousActions[0], -1f, 1f);
        float turn = Mathf.Clamp(actions.ContinuousActions[1], -1f, 1f);
        float lift = Mathf.Clamp(actions.ContinuousActions[2], -1f, 1f);

        // Movimento
        Quaternion deltaRot = Quaternion.Euler(0f, turn * rotationSpeed * Time.deltaTime, 0f);
        rb.MoveRotation(rb.rotation * deltaRot);

        Vector3 moveDir = transform.forward * move * moveSpeed * Time.deltaTime;
        Vector3 verticalMove = Vector3.up * lift * verticalSpeed * Time.deltaTime;
        rb.MovePosition(rb.position + moveDir + verticalMove);

        // -------------------------
        // ★ Recompensa de Aproximação
        // -------------------------
        if (target != null)
        {
            float distance = Vector3.Distance(transform.position, target.position);
            float delta = lastDistanceToTarget - distance;

            AddReward(delta * 0.4f);
            lastDistanceToTarget = distance;

            // -------------------------
            // ★ Recompensa Angular (NOVA)
            // -------------------------
            Vector3 toTarget = (target.position - transform.position).normalized;

            float angle = Vector3.Angle(transform.forward, toTarget);
            float angleReward = Mathf.Clamp01(1f - angle / 180f); // 1 quando alinhado

            AddReward(angleReward * 0.02f);

            // -------------------------
            // ★ Anti-travamento
            // -------------------------
            if (distance < lastProgressDistance - minImprovement)
            {
                lastProgressDistance = distance;
                noProgressTimer = 0f;
            }
            else
            {
                noProgressTimer += Time.deltaTime;

                if (noProgressTimer >= noProgressLimit)
                {
                    Debug.Log("EPISÓDIO ENCERRADO POR FALTA DE PROGRESSO");
                    AddReward(-3f);
                    EndEpisode();
                    return;
                }
            }
        }

        // Colisão frente
        if (Physics.Raycast(transform.position, transform.forward, out RaycastHit hitInfo, 1f, obstacleMask))
        {
            AddReward(-2f);
            EndEpisode();
            return;
        }

        // Cair na água/chão
        if (transform.position.y < 0.3f)
        {
            AddReward(-2f);
            EndEpisode();
            return;
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Target"))
        {
            Debug.Log("ALVO ALCANÇADO!");
            AddReward(20f);
            EndEpisode();
            return;
        }

        int layer = other.gameObject.layer;

        if (layer == wallLayer || layer == obstacleLayer)
        {
            Debug.Log($"COLIDIU COM OBSTÁCULO: {other.gameObject.name}");
            AddReward(-6f);
            EndEpisode();
        }
    }

    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var cont = actionsOut.ContinuousActions;
        cont[0] = Input.GetAxis("Vertical");
        cont[1] = Input.GetAxis("Horizontal");
        cont[2] = Input.GetKey(KeyCode.Space) ? 1f : 0f;
    }
}
