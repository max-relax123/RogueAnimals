using UnityEngine;
using System.Collections;

namespace KevinIglesias
{
    public enum SoldierWeapons { None, AssaultRifle, Bazooka, Rifle, Gun, DualGun }
    public enum SoldierPosition { StandUp, Crouch, Prone }
    public enum SoldierAction
    {
        Nothing, HoldWeapon, Salute, WeaponChange, Shoot01, Shoot02, Shoot03,
        PreciseShoot01, PreciseShoot02, PreciseShoot03, Grenade01L, Grenade02L,
        Grenade01R, Grenade02R, Reload, Aim, AimPrecise, Damage01, Damage02,
        Damage03, Damage04, Damage05, Death01, Death02, Death03, Death04,
        Death05, ProneDeath, ProneDamage, Jump, Roll, RunSlide, ChangeWeapons
    }
    public enum SoldierMovement { NoMovement, Walk, Run, Sprint, StrafeL, StrafeR }
    public enum UnsheatheWeapons { GetAssaultRifle, GetRifle, GetBazooka, GetGun, GetGuns }

    public class HumanSoldierController : MonoBehaviour
    {
        public Animator animator;
        public SoldierWeapons equippedWeapon;
        public SoldierPosition position;
        public SoldierAction action;
        public SoldierMovement movement;
        public GameObject[] weapons;
        public bool isAiming;

        private IEnumerator changingWeaponsCoroutine;
        private int currentWeapon;
        private SoldierWeapons lastWeapon;
        private SoldierPosition lastPosition;
        private SoldierMovement lastMovement;
        private bool lastAiming;
        private int[] idleHashes;
        private int[] aimUpperHashes;
        private float shootRecoverTimer;

        void Start() => ApplyBaseStates();

        void Update()
        {
            if (idleHashes == null && lastMovement == SoldierMovement.NoMovement && !lastAiming && !animator.IsInTransition(0))
            {
                idleHashes = new int[animator.layerCount];
                for (int i = 0; i < animator.layerCount; i++)
                {
                    idleHashes[i] = animator.GetCurrentAnimatorStateInfo(i).fullPathHash;
                }
            }

            if (isAiming && aimUpperHashes == null && shootRecoverTimer <= 0f && animator.layerCount > 1 && !animator.IsInTransition(1))
            {
                int currentUpper = animator.GetCurrentAnimatorStateInfo(1).fullPathHash;
                if (idleHashes != null && currentUpper != idleHashes[1])
                {
                    aimUpperHashes = new int[animator.layerCount];
                    for (int i = 1; i < animator.layerCount; i++)
                    {
                        aimUpperHashes[i] = animator.GetCurrentAnimatorStateInfo(i).fullPathHash;
                    }
                }
            }

            if (equippedWeapon != lastWeapon || position != lastPosition)
            {
                idleHashes = null;
                aimUpperHashes = null;
                ApplyBaseStates();
            }

            if (shootRecoverTimer > 0f)
            {
                shootRecoverTimer -= Time.deltaTime;
                if (shootRecoverTimer <= 0f)
                {
                    SyncStates();
                }
            }

            if (movement != lastMovement || isAiming != lastAiming)
            {
                SyncStates();
            }

            if (action != SoldierAction.Nothing && action != SoldierAction.ChangeWeapons)
            {
                ResetTriggers();
                animator.SetTrigger(equippedWeapon.ToString());
                animator.SetTrigger(action.ToString());
                if (action.ToString().Contains("Shoot") || action == SoldierAction.Reload)
                {
                    shootRecoverTimer = 0.22f;
                }
                action = SoldierAction.Nothing;
            }

            if (action == SoldierAction.ChangeWeapons && changingWeaponsCoroutine == null)
            {
                changingWeaponsCoroutine = ChangingWeapons();
                StartCoroutine(changingWeaponsCoroutine);
            }
            else if (action != SoldierAction.ChangeWeapons && changingWeaponsCoroutine != null)
            {
                StopCoroutine(changingWeaponsCoroutine);
                changingWeaponsCoroutine = null;
            }
        }

        private void CrossFadeIfDifferent(int targetHash, float duration, int layer)
        {
            if (targetHash == 0 || layer >= animator.layerCount) return;
            AnimatorStateInfo current = animator.IsInTransition(layer)
                ? animator.GetNextAnimatorStateInfo(layer)
                : animator.GetCurrentAnimatorStateInfo(layer);
            if (current.fullPathHash != targetHash)
            {
                animator.CrossFadeInFixedTime(targetHash, duration, layer);
            }
        }

        private void ResetTriggers()
        {
            foreach (var p in animator.parameters)
            {
                if (p.type == AnimatorControllerParameterType.Trigger) animator.ResetTrigger(p.nameHash);
            }
        }

        private void ApplyBaseStates()
        {
            ResetTriggers();
            animator.SetTrigger(equippedWeapon.ToString());
            animator.SetTrigger(position.ToString());
            animator.SetTrigger(movement.ToString());
            lastWeapon = equippedWeapon;
            lastPosition = position;
            lastMovement = movement;
        }

        private void SyncStates()
        {
            ResetTriggers();
            bool moving = movement != SoldierMovement.NoMovement;

            if (!moving)
            {
                if (idleHashes != null)
                {
                    for (int i = 0; i < idleHashes.Length; i++)
                    {
                        CrossFadeIfDifferent(idleHashes[i], 0.1f, i);
                    }
                }
            }
            else
            {
                animator.SetTrigger(equippedWeapon.ToString());
                animator.SetTrigger(position.ToString());
                animator.SetTrigger(movement.ToString());
            }

            if (shootRecoverTimer <= 0f)
            {
                if (!isAiming)
                {
                    if (moving && idleHashes != null)
                    {
                        for (int i = 1; i < idleHashes.Length; i++)
                        {
                            CrossFadeIfDifferent(idleHashes[i], 0.1f, i);
                        }
                    }
                }
                else if (aimUpperHashes != null)
                {
                    for (int i = 1; i < aimUpperHashes.Length; i++)
                    {
                        animator.CrossFadeInFixedTime(aimUpperHashes[i], 0.1f, i);
                    }
                }
                else
                {
                    animator.SetTrigger(equippedWeapon.ToString());
                    animator.SetTrigger("Aim");
                }
            }

            lastMovement = movement;
            lastAiming = isAiming;
        }

        private IEnumerator ChangingWeapons()
        {
            currentWeapon = (currentWeapon + 1) % 5;
            animator.SetTrigger(((UnsheatheWeapons)currentWeapon).ToString());
            yield return new WaitForSeconds(1.5f);
            changingWeaponsCoroutine = ChangingWeapons();
            StartCoroutine(changingWeaponsCoroutine);
        }

        public void ChangeWeapon(SoldierWeapons newWeapon)
        {
            for (int i = 0; i < weapons.Length; i++) weapons[i].SetActive(false);
            weapons[(int)newWeapon - 1].SetActive(true);
            if (newWeapon == SoldierWeapons.DualGun) weapons[(int)SoldierWeapons.Gun - 1].SetActive(true);
        }
    }
}
