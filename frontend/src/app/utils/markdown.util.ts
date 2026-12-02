import { DomSanitizer, SafeHtml } from '@angular/platform-browser';

/**
 * Безопасный легковесный Markdown -> HTML парсер для ответов AI-агента:
 * экранирует сырой HTML, затем форматирует заголовки, жирный/курсив, инлайн-код, блоки кода и списки.
 */
export function renderChatMarkdownHtml(raw: string): string {
  if (!raw) return '';

  const escaped = raw
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;');

  const codeBlocks: string[] = [];
  const withPlaceholders = escaped.replace(/```(?:[\w-]+)?\n?([\s\S]*?)```/g, (_, code) => {
    const idx = codeBlocks.length;
    codeBlocks.push(`<pre><code>${code.trim()}</code></pre>`);
    return `\u0000CODE_${idx}\u0000`;
  });

  const formatInline = (line: string): string => {
    const masks: string[] = [];
    const safe = line.replace(/\*{3,}/g, (m) => {
      const idx = masks.length;
      masks.push(m);
      return `\u0000MASK_${idx}\u0000`;
    });
    return safe
      .replace(/`([^`\n]+)`/g, '<code>$1</code>')
      .replace(/\*\*([^*]+)\*\*/g, '<strong>$1</strong>')
      .replace(/__([^_]+)__/g, '<strong>$1</strong>')
      .replace(/(^|[\s(])\*([^*\n]+)\*(?=[\s.,!?:;)]|$)/g, '$1<em>$2</em>')
      .replace(/\u0000MASK_(\d+)\u0000/g, (_, idx) => masks[Number(idx)] || '');
  };

  const lines = withPlaceholders.split(/\r?\n/);
  const out: string[] = [];
  let listType: 'ul' | 'ol' | null = null;

  const closeList = () => {
    if (listType) {
      out.push(`</${listType}>`);
      listType = null;
    }
  };

  for (const rawLine of lines) {
    const line = rawLine.trim();
    if (!line) {
      closeList();
      continue;
    }

    if (/^\u0000CODE_\d+\u0000$/.test(line)) {
      closeList();
      out.push(line);
      continue;
    }

    const heading = line.match(/^(#{1,4})\s+(.+)$/);
    if (heading) {
      closeList();
      const lvl = Math.min(4, heading[1].length);
      out.push(`<h${lvl}>${formatInline(heading[2])}</h${lvl}>`);
      continue;
    }

    const ul = line.match(/^[-*•]\s+(.+)$/);
    if (ul) {
      if (listType !== 'ul') {
        closeList();
        listType = 'ul';
        out.push('<ul>');
      }
      out.push(`<li>${formatInline(ul[1])}</li>`);
      continue;
    }

    const ol = line.match(/^\d+[.)]\s+(.+)$/);
    if (ol) {
      if (listType !== 'ol') {
        closeList();
        listType = 'ol';
        out.push('<ol>');
      }
      out.push(`<li>${formatInline(ol[1])}</li>`);
      continue;
    }

    closeList();
    out.push(`<p>${formatInline(line)}</p>`);
  }
  closeList();

  return out
    .join('')
    .replace(/\u0000CODE_(\d+)\u0000/g, (_, idx) => codeBlocks[Number(idx)] || '');
}

export function renderChatMarkdown(sanitizer: DomSanitizer, raw: string): SafeHtml {
  return sanitizer.bypassSecurityTrustHtml(renderChatMarkdownHtml(raw));
}
