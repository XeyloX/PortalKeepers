using UnityEngine;
using UnityEngine.InputSystem;

// Fixture-only runtime probe for the dedicated MCP Play Mode acceptance
// harness. It forwards measured keyboard/mouse, gamepad and touch actions to
// transform movement so tutor_input assertions observe real Input System
// actuation rather than a hard-coded pass.
public class TutorMcpPlayDriver : MonoBehaviour
{
    public float Speed = 2f;
    private PlayerInput input;
    private InputAction move;
    private InputAction gamepadMove;
    private InputAction touchPress;

    private void Awake()
    {
        input = GetComponent<PlayerInput>();
    }

    private void Update()
    {
        if(input == null || input.actions == null) return;
        if(move == null) move = input.actions.FindAction("Move", false);
        if(gamepadMove == null) gamepadMove = input.actions.FindAction("GamepadMove", false);
        if(touchPress == null) touchPress = input.actions.FindAction("TouchPress", false);
        bool active = false;
        if(move != null && move.ReadValue<float>() > .5f) active = true;
        if(gamepadMove != null && gamepadMove.ReadValue<Vector2>().magnitude > .25f) active = true;
        if(touchPress != null && touchPress.ReadValue<float>() > .5f) active = true;
        if(active) transform.position += Vector3.forward * Speed * Time.deltaTime;
    }
}
