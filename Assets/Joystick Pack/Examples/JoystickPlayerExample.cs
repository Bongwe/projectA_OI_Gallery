using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class JoystickPlayerExample : MonoBehaviour
{
    public float speed;
    public VariableJoystick variableJoystick;
    public Rigidbody rb;

    void Awake()
    {
        if (rb == null)
            rb = GetComponent<Rigidbody>();

        if (rb == null)
            Debug.LogError($"{name}: JoystickPlayerExample needs a Rigidbody. Add one to this GameObject or assign 'rb' in the Inspector.", this);
        if (variableJoystick == null)
            Debug.LogError($"{name}: JoystickPlayerExample needs 'variableJoystick' assigned in the Inspector.", this);
    }

    public void FixedUpdate()
    {
        if (rb == null || variableJoystick == null)
            return;

        Vector3 direction = Vector3.forward * variableJoystick.Vertical + Vector3.right * variableJoystick.Horizontal;
        rb.AddForce(direction * speed * Time.fixedDeltaTime, ForceMode.VelocityChange);
    }
}