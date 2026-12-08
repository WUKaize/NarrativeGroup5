using System;
using System.Collections;
using TMPro;
using UnityEngine;

// 独立的打字机组件：只负责"把文字一个字一个字显示出来"
// 它不含任何对话流程逻辑，谁需要打字效果就调用它
public class SceneTypewriter : MonoBehaviour
{
    private Coroutine typingCoroutine;
    private TMP_Text targetText;
    private string fullText;
    private bool isTyping;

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

        foreach (char c in text)
        {
            target.text += c;
            yield return new WaitForSeconds(speed);
        }

        isTyping = false;
        typingCoroutine = null;
        if (onDone != null)
        {
            onDone();
        }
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
        isTyping = false;
    }
}
