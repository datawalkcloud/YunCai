export type CertificatePreviewAction = 'check' | 'submit' | 'receipt' | 'download'

export type CertificatePreviewReply =
  | { phase: 'preview' | 'submitted' | 'downloadRequested' }
  | { phase: 'issued'; total: string; files: number; issuedAt: string }
  | { phase: 'unavailable' }

/** 只操作插件自己创建、且已由后台核对门户源与文档身份的税局预览。 */
export function actOnCertificatePreview(
  action: CertificatePreviewAction,
  seal: string,
  origin: string,
  establish = false,
): CertificatePreviewReply {
  const previewPath = '/skzx/view/skzs/publishTax'
  if (!/^https:\/\/[A-Za-z0-9.-]+(?::\d{1,5})?$/.test(origin) ||
      location.origin !== origin || location.pathname !== previewPath || !document.body) return { phase: 'unavailable' }

  const isolated = globalThis as typeof globalThis & { yuncaiCertificatePreview?: { seal: string; url: string } }
  if (!establish && (isolated.yuncaiCertificatePreview?.seal !== seal ||
      isolated.yuncaiCertificatePreview.url !== location.href)) return { phase: 'unavailable' }

  function visible(element: HTMLElement): boolean {
    return element.getClientRects().length > 0 && !element.closest('[hidden], [aria-hidden="true"]') &&
      getComputedStyle(element).visibility === 'visible'
  }

  const text = document.body.innerText.replace(/[\u00a0\u3000]/g, ' ')
  const isSuccess = text.split('\n').some((line) => line.trim() === '开具成功')
  if (isSuccess) {
    const total = /税费金额合计\s*[:：]?\s*(-?[\d,]+\.\d{2})\s*元/u.exec(text)?.[1]?.replaceAll(',', '') ?? ''
    const receiptFields = /证明开具时间\s*证明文件数量\s*(\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2})\s+(\d+)/u.exec(text)
    const files = Number(receiptFields?.[2] ?? '')
    if (!total || !receiptFields || !Number.isSafeInteger(files) || files < 1 || files > 100) return { phase: 'unavailable' }
    if (action === 'download') {
      const links = Array.from(document.querySelectorAll<HTMLElement>('a,button,[role="button"]')).filter((item) =>
        /^完税证明下载[（(]PDF格式[）)]$/iu.test(item.innerText.replace(/\s+/g, '')) && visible(item))
      if (links.length !== 1) return { phase: 'unavailable' }
      links[0].click()
      return { phase: 'downloadRequested' }
    }
    return { phase: 'issued', total, files, issuedAt: receiptFields[1].replace(/\s+/g, ' ') }
  }

  if (action === 'receipt' || action === 'download') return { phase: 'unavailable' }
  const buttons = Array.from(document.querySelectorAll<HTMLElement>('button,[role="button"]')).filter((item) =>
    item.innerText.trim() === '开具' && visible(item) && !item.matches(':disabled,[aria-disabled="true"]'))
  const viewer = Array.from(document.querySelectorAll<HTMLElement>('iframe,embed,object,canvas')).some(visible)
  if (buttons.length !== 1 || !viewer || !text.includes('开具税收完税证明')) return { phase: 'unavailable' }
  if (action === 'submit') {
    buttons[0].click()
    return { phase: 'submitted' }
  }
  if (establish) isolated.yuncaiCertificatePreview = { seal, url: location.href }
  return { phase: 'preview' }
}
