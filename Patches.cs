using HarmonyLib;
using System.Collections;
using System.Threading;
using UnityEngine;

namespace ThrowableRopes
{
    internal class Patches
    {
        [HarmonyPatch(typeof(PickupableBoatMooringRope))]
        private static class MooringRopePatches
        {
            [HarmonyPatch("OnTriggerEnter")]
            [HarmonyPrefix]
            public static bool OnTriggerEnterPatch(Collider other, PickupableBoatMooringRope __instance, SpringJoint ___mooredToSpring, GoPointer ___held, Vector3 ___initialPos)
            {
                if (other.CompareTag("EmbarkColPlayer") && other.GetComponent<BoatEmbarkCollider>() is BoatEmbarkCollider col)
                {
                    Physics.IgnoreCollision(col.GetTopmostBoatParent().GetComponent<CapsuleCollider>(), __instance.GetComponent<BoxCollider>());
                }
                if (___mooredToSpring == null && !___held && __instance.transform.localPosition != ___initialPos)
                {
                    GPButtonDockMooring component = other.GetComponent<GPButtonDockMooring>();
                    if (component != null && __instance.GetComponent<Rigidbody>() is Rigidbody rb && !rb.isKinematic)
                    {
                        rb.isKinematic = true;
                        __instance.GetComponent<BoxCollider>().enabled = false;
                        __instance.ThrowRopeTo(component);
                        return false;
                    }
                }
                return true;
            }
            [HarmonyPatch("MoorTo")]
            [HarmonyPostfix]
            public static void MoorToPatch(PickupableBoatMooringRope __instance)
            {
                __instance.GetComponent<Rigidbody>().isKinematic = true;
                __instance.GetComponent<BoxCollider>().enabled = false;
            }
            [HarmonyPatch("Update")]
            [HarmonyPostfix]
            public static void UpdatePatch(PickupableBoatMooringRope __instance, float ___outCurrentSqrDist, float ___maxLength, GoPointer ___held)
            {
                if (!___held && !__instance.IsMoored() && ___outCurrentSqrDist > ___maxLength)
                {
                    Debug.Log("Length limit of mooring rope exceeded, returning");
                    __instance.GetComponent<Rigidbody>().isKinematic = true;
                }
            }
            [HarmonyPatch("Awake")]
            [HarmonyPostfix]
            public static void AwakePatch(PickupableBoatMooringRope __instance)
            {
                var rb = __instance.gameObject.AddComponent<Rigidbody>();
                rb.isKinematic = true;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                rb.constraints = RigidbodyConstraints.FreezeRotation;
                rb.drag = 0.5f;
                float rad = __instance.GetComponent<SphereCollider>().radius;
                var box = __instance.gameObject.AddComponent<BoxCollider>();
                box.size = new Vector2(rad, rad);
                box.enabled = false;
            }
            [HarmonyPatch("OnDrop")]
            [HarmonyPrefix]
            public static bool OnDropPatch(PickupableBoatMooringRope __instance, bool ___throwing, float ___outCurrentSqrDist, float ___maxLength)
            {
                if (!___throwing)
                {
                    float t = ___outCurrentSqrDist < ___maxLength? Thrower.timeout + Thrower.currentThrowPower : 0;
                    __instance.StartCoroutine(WaitToRetract(__instance.GetComponent<Rigidbody>(), t));
                }
                return false;
            }

            internal static IEnumerator WaitToRetract(Rigidbody heldRigidbody, float time)
            {
                var rope = heldRigidbody.GetComponent<PickupableBoatMooringRope>();
                var sphere = heldRigidbody.GetComponent<SphereCollider>();
                float maxDist = (float)AccessTools.Field(rope.GetType(), "maxLength").GetValue(rope);
                heldRigidbody.GetComponent<BoxCollider>().enabled = true;
                heldRigidbody.isKinematic = false;
                yield return new WaitForFixedUpdate();
                yield return new WaitForEndOfFrame();
                float initialRadius = sphere.radius;
                sphere.radius = Thrower.triggerRadius;
                float counter = time;
                while (counter > 0)
                {
                    yield return new WaitForEndOfFrame();
                    if (heldRigidbody.isKinematic || rope.held)
                    {
                        heldRigidbody.isKinematic = true;
                        sphere.radius = initialRadius;
                        yield break;
                    }
                    counter -= Time.deltaTime;

                }

                //yield return new WaitForSeconds(timeout);
                sphere.radius = initialRadius;
                heldRigidbody.GetComponent<BoxCollider>().enabled = false;

                heldRigidbody.isKinematic = true;
                Vector3 to = (Vector3)AccessTools.Field(rope.GetType(), "initialPos").GetValue(rope);
                AccessTools.Field(rope.GetType(), "throwing").SetValue(rope, true);
                heldRigidbody.GetComponent<Collider>().enabled = false;
                float t = 0f;
                while (t <= 0.8f)
                {
                    heldRigidbody.transform.localPosition = Vector3.Lerp(heldRigidbody.transform.localPosition, to, t / 0.8f);
                    t += Time.deltaTime;
                    yield return new WaitForEndOfFrame();
                }

                heldRigidbody.GetComponent<Collider>().enabled = true;
                AccessTools.Field(rope.GetType(), "throwing").SetValue(rope, false);
                
            }
        }
        [HarmonyPatch(typeof(GoPointer))]
        public static class Thrower
        {
            internal static float currentThrowPower;
            static float initialHoldDist;
            internal static float timeout = 1f;
            internal static float searchRadius = 1f;
            internal static float triggerRadius = 0.5f;

            [HarmonyPatch("PickUpItem")]
            [HarmonyPostfix]
            private static void PickUpItem(PickupableItem item)
            {
                initialHoldDist = item.holdDistance;
            }

            [HarmonyPatch("LateUpdate")]
            [HarmonyPostfix]
            private static void LateUpdate(GoPointer __instance, PickupableItem ___heldItem, float ___timerAfterPickup, GoPointerButton ___pointedAtButton, float ___throwDelay)
            {
                if ((bool)___heldItem && ___timerAfterPickup >= 0.66f && ___pointedAtButton == null && ___heldItem.GetComponent<PickupableBoatMooringRope>() && ___heldItem.GetComponent<Rigidbody>() is Rigidbody component)
                {
                    if (GameInput.GetKey(InputName.Throw) || (Settings.autoThrow && GameInput.GetKey(InputName.PickUp)))
                    {
                        currentThrowPower += Time.deltaTime;
                        if (currentThrowPower > 1f)
                        {
                            currentThrowPower = 1f;
                        }
                        float num2 = Mathf.Lerp(0, 0.25f, currentThrowPower);
                        ___heldItem.transform.Translate(__instance.transform.forward * (0f - num2), Space.World);
                        ___heldItem.holdDistance = initialHoldDist - num2;
                    }
                    else if (GameInput.GetKeyUp(InputName.Throw) || GameInput.GetKeyUp(InputName.PickUp))
                    {
                        if (GameInput.GetKeyUp(InputName.Throw))
                        {
                            if (currentThrowPower > ___throwDelay)
                            {
                                __instance.StartCoroutine(ThrowItemAfterDelay(__instance, component, currentThrowPower - ___throwDelay));
                                component.isKinematic = false;
                            }
                            ___heldItem.OnDrop();
                            ___heldItem.holdDistance = initialHoldDist;
                            __instance.DropItem();

                        }

                        currentThrowPower = 0f;
                    }
                }
            }

            private static IEnumerator ThrowItemAfterDelay(GoPointer parent, Rigidbody heldRigidbody, float force)
            {
                yield return new WaitForFixedUpdate();
                if (force > 1f)
                {
                    force = 1f;
                }
                heldRigidbody.AddForce(parent.transform.forward * parent.throwForce * force * heldRigidbody.mass);

            }
        }
    }
}
