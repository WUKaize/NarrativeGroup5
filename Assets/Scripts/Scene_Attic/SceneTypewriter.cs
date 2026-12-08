using System;
using System.Collections;
using TMPro;
using UnityEngine;

// 独立的打字机组件：只负责"把文字一个字一个字显示出来" + 打字音效
// 它不含任何对话流程逻辑，谁需要打字效果就调用它
public class SceneTypewriter : MonoBehaviour
{
    [Header("打字音效")]
    public AudioClip typeSfx;                    // 不拖会自动从 Resources/Audio/Vocal/keyboardTyping 加载
    public AudioSource sfxSource;                // 不拖会自动创建
    [Range(0f, 1f)] public float sfxVolume = 0.35f;

    // true  ：打字期间持续播放（适配 1 秒以上的长音效，不会叠音、不会吵）
    // false ：按时间间隔"嘀"一下（适配很短的点击音效）
    public bool loopWhileTyping = true;
    public float tickMinInterval = 0.12f;        // 只有 loopWhileTyping = false 才会用到

    private Coroutine typingCoroutine;
    private TMP_Text targetText;
    private string fullText;
    private bool isTyping;
    private float lastTickTime = -999f;

    void Awake()
    {
        EnsureAudio();
    }

    // 保证有音频源、有音效资源（Inspector 不拖也能正常工作）
    void EnsureAudio()
    {
        if (sfxSource == null)
        {
            sfxSource = GetComponent<AudioSource>();
            if (sfxSource == null)
            {
                sfxSource = gameObject.AddComponent<AudioSource>();
            }
        }

        sfxSource.playOnAwake = false;
        sfxSource.loop = false;
        sfxSource.spatialBlend = 0f;   // 2D 音效，不受相机位置影响
        sfxSource.volume = sfxVolume;

        if (typeSfx == null)
        {
            typeSfx = Resources.Load<AudioClip>("Audio/Vocal/keyboardTyping");
            if (typeSfx == null)
            {
                Debug.LogWarning("未找到打字音效: Resources/Audio/Vocal/keyboardTyping");
            }
        }
    }

    void OnDisable()
    {
        StopTypeSound();
    }

    // 开始逐字显示
    //   target   : 要显示的文字框
    //   text     : 完整文字
    //   speed    : 每个字之间的间隔秒数
    //   onDone   : 打完后的回调（比如显示"下一句"按钮）
    public void StartTyping(TMP_Text target, string text, float speed, Action onDone)
    {
        if (typingCoroutine != null)
        {
            StopCoroutine(typingCoroutine);
        }
        typingCoroutine = StartCoroutine(TypeRoutine(target, text, speed, onDone));
    }

    IEnumerator TypeRoutine(TMP_Text target, string text, float speed, Action onDone)
    {
        isTyping = true;
        targetText = target;
        fullText = text;
        target.text = "";

        StartTypeSound();

        foreach (char c in text)
        {
            target.text += c;

            // 短音效模式：按时间间隔触发，不会出现一堆音效叠在一起
            if (!loopWhileTyping)
            {
                TickSound();
            }

            yield return new WaitForSeconds(speed);
        }

        StopTypeSound();

        isTyping = false;
        typingCoroutine = null;
        if (onDone != null)
        {
            onDone();
        }
    }

    // 打字开始：长音效模式下，整段打字期间持续播放这一次
    void StartTypeSound()
    {
        if (typeSfx == null || sfxSource == null) return;

        if (loopWhileTyping)
        {
            sfxSource.Stop();
            sfxSource.clip = typeSfx;
            sfxSource.loop = true;
            sfxSource.volume = sfxVolume;
            sfxSource.Play();
        }
        else
        {
            lastTickTime = -999f;
        }
    }

    // 打字结束 / 被打断：立刻停掉音效，避免尾音拖在下一句上
    void StopTypeSound()
    {
        if (sfxSource == null) return;
        if (sfxSource.isPlaying) sfxSource.Stop();
        sfxSource.loop = false;
    }

    // 短音效模式：两次点击音之间至少间隔 tickMinInterval 秒
    void TickSound()
    {
        if (typeSfx == null || sfxSource == null) return;
        if (Time.unscaledTime - lastTickTime < tickMinInterval) return;

        lastTickTime = Time.unscaledTime;
        sfxSource.PlayOneShot(typeSfx, sfxVolume);
    }

    // 立刻把整段文字显示出来（玩家点击跳过打字时用）
    public void Complete()
    {
        if (typingCoroutine != null)
        {
            StopCoroutine(typingCoroutine);
            typingCoroutine = null;
        }
        if (targetText != null)
        {
            targetText.text = fullText;
        }
        StopTypeSound();
        isTyping = false;
    }

    // 是否在打字中
    public bool IsTyping()
    {
        return isTyping;
    }

    // 强制停止，不补全（关闭面板时用）
    public void Stop()
    {
        if (typingCoroutine != null)
        {
            StopCoroutine(typingCoroutine);
            typingCoroutine = null;
        }
        StopTypeSound();
        isTyping = false;
    }
}
