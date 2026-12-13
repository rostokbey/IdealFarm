using UnityEngine;

namespace IdealFarm
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class FarmPlayer : MonoBehaviour
    {
        public Camera followCamera;
        public Transform visual, leftLeg, rightLeg, leftArm, rightArm;
        public float walkSpeed = 4.5f;
        public float runSpeed = 7f;
        public Vector3 cameraOffset = new Vector3(12f, 15f, -18f);
        public float zoom = 10f;
        [System.NonSerialized] public bool PremiumUI, InputBlocked;
        CharacterController controller;
        float verticalSpeed, walkPhase, gait;
        int finger = -1;
        bool mouseDragging;
        Vector2 stick;
        Texture2D disc;
        GUIStyle heading, small;

        float StickRadius => Mathf.Clamp(Mathf.Min(Screen.width, Screen.height)*.105f, 38f, 90f);
        Vector2 StickCenter => new Vector2(StickRadius+22f, StickRadius+22f);

        void Awake()
        {
            controller = GetComponent<CharacterController>();
            Application.targetFrameRate = 60;
            if (!followCamera) followCamera = Camera.main;
            SnapCamera();
        }

        void SnapCamera()
        {
            if (!followCamera) return;
            Vector3 target = transform.position + Vector3.up * 1.05f;
            followCamera.transform.position = target + cameraOffset;
            followCamera.transform.rotation = Quaternion.LookRotation(-cameraOffset);
            followCamera.orthographic = true;
            followCamera.orthographicSize = zoom;
        }

        void Update()
        {
            ReadStick();
            Vector2 input = stick;
#if ENABLE_LEGACY_INPUT_MANAGER
            input.x += (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1 : 0) - (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1 : 0);
            input.y += (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) ? 1 : 0) - (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) ? 1 : 0);
            bool running = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            zoom = Mathf.Clamp(zoom - Input.mouseScrollDelta.y * 1.1f, 6f, 18f);
#else
            bool running = false;
#endif
            if(InputBlocked){input=Vector2.zero;stick=Vector2.zero;finger=-1;mouseDragging=false;}
            input = Vector2.ClampMagnitude(input, 1f);
            Vector3 forward = followCamera ? followCamera.transform.forward : Vector3.forward;
            forward.y = 0f; forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 move = right * input.x + forward * input.y;
            float speed = running ? runSpeed : walkSpeed;
            if (controller.isGrounded && verticalSpeed < 0f) verticalSpeed = -2f;
            verticalSpeed = Mathf.Max(-20f, verticalSpeed - 20f * Time.deltaTime);
            controller.Move((move * speed + Vector3.up * verticalSpeed) * Time.deltaTime);
            Vector3 flat = new Vector3(controller.velocity.x, 0f, controller.velocity.z);
            if (move.sqrMagnitude > .015f)
                visual.rotation = Quaternion.Slerp(visual.rotation, Quaternion.LookRotation(move), 1f-Mathf.Exp(-14f*Time.deltaTime));
            float activity = Mathf.Clamp01(flat.magnitude / walkSpeed);
            gait = Mathf.MoveTowards(gait, activity, Time.deltaTime * 7f);
            walkPhase += Time.deltaTime * (running ? 13f : 9f) * gait;
            float swing = Mathf.Sin(walkPhase) * 32f * gait;
            if (leftLeg) leftLeg.localRotation = Quaternion.Euler(swing,0,0);
            if (rightLeg) rightLeg.localRotation = Quaternion.Euler(-swing,0,0);
            if (leftArm) leftArm.localRotation = Quaternion.Euler(-swing*.8f,0,-8f);
            if (rightArm) rightArm.localRotation = Quaternion.Euler(swing*.8f,0,8f);
            if (transform.position.y < -5f)
            {
                controller.enabled = false;
                transform.position = new Vector3(0,.15f,-5);
                controller.enabled = true;
                verticalSpeed = 0f;
                SnapCamera();
            }
        }

        void LateUpdate()
        {
            if (!followCamera) return;
            Vector3 target = transform.position + Vector3.up*1.05f + cameraOffset;
            float blend = 1f - Mathf.Exp(-8f*Time.deltaTime);
            followCamera.transform.position = Vector3.Lerp(followCamera.transform.position,target,blend);
            followCamera.orthographicSize = Mathf.Lerp(followCamera.orthographicSize,zoom,blend);
        }

        void ReadStick()
        {
            stick = Vector2.zero;
#if ENABLE_LEGACY_INPUT_MANAGER
            float r = StickRadius;
            Vector2 center = StickCenter;
            if (Input.touchCount > 0)
            {
                mouseDragging = false;
                bool found = false;
                for (int i=0;i<Input.touchCount;i++)
                {
                    Touch t = Input.GetTouch(i);
                    if (finger == -1 && t.phase == TouchPhase.Began && Vector2.Distance(t.position,center)<=r*1.2f) finger = t.fingerId;
                    if (t.fingerId != finger) continue;
                    found = true;
                    if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled) { finger = -1; break; }
                    stick = Vector2.ClampMagnitude((t.position-center)/(r*.72f),1f);
                    break;
                }
                if (!found) finger = -1;
                return;
            }
            finger = -1;
            Vector2 mouse = Input.mousePosition;
            if (Input.GetMouseButtonDown(0) && Vector2.Distance(mouse,center)<=r*1.2f) mouseDragging = true;
            if (!Input.GetMouseButton(0)) mouseDragging = false;
            if (mouseDragging) stick = Vector2.ClampMagnitude((mouse-center)/(r*.72f),1f);
#endif
        }

        void OnApplicationFocus(bool focused) { if (!focused) { finger=-1; mouseDragging=false; stick=Vector2.zero; } }

        void OnGUI()
        {
            if(PremiumUI&&InputBlocked)return;
            if (!disc)
            {
                disc = new Texture2D(64,64,TextureFormat.RGBA32,false);
                disc.wrapMode = TextureWrapMode.Clamp;
                var pixels = new Color[64*64];
                for(int y=0;y<64;y++) for(int x=0;x<64;x++)
                {
                    float d = Vector2.Distance(new Vector2(x,y),new Vector2(31.5f,31.5f));
                    pixels[y*64+x] = new Color(1,1,1,Mathf.Clamp01(31.5f-d));
                }
                disc.SetPixels(pixels); disc.Apply(false,true);
                heading = new GUIStyle(GUI.skin.label) { fontSize=19, fontStyle=FontStyle.Bold, alignment=TextAnchor.MiddleLeft };
                heading.normal.textColor = Color.white;
                small = new GUIStyle(GUI.skin.label) { fontSize=12, alignment=TextAnchor.MiddleCenter };
                small.normal.textColor = Color.white;
            }
            Color old = GUI.color;
            if(!PremiumUI) {
            GUI.color = new Color(.12f,.24f,.15f,.9f);
            GUI.DrawTexture(new Rect(12,12,215,50),Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(24,15,195,24),"IDEAL CIFTLIK",heading);
            GUI.Label(new Rect(16,39,206,17),"WASD / JOYSTICK  |  SHIFT",small);
            }
            float r = StickRadius;
            Vector2 c = new Vector2(StickCenter.x,Screen.height-StickCenter.y);
            GUI.color = new Color(.10f,.23f,.15f,.55f);
            GUI.DrawTexture(new Rect(c.x-r,c.y-r,r*2,r*2),disc);
            float knob = r*.36f;
            Vector2 k = c+new Vector2(stick.x,-stick.y)*r*.58f;
            GUI.color = new Color(.88f,.96f,.82f,.9f);
            GUI.DrawTexture(new Rect(k.x-knob,k.y-knob,knob*2,knob*2),disc);
            GUI.color = Color.white;
            if (!PremiumUI && GUI.Button(new Rect(Screen.width-104,14,40,34),"+")) zoom = Mathf.Max(6f,zoom-1.5f);
            if (!PremiumUI && GUI.Button(new Rect(Screen.width-58,14,40,34),"-")) zoom = Mathf.Min(18f,zoom+1.5f);
            GUI.color=old;
        }
        void OnDestroy() { if (disc) Destroy(disc); }
    }
}