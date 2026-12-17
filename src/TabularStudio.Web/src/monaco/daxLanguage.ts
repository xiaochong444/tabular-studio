import type * as Monaco from 'monaco-editor';
import { BUILTIN_DAX_SNIPPETS, findDaxFunctionDoc, loadCustomSnippets } from '../data/daxCatalog';

let registered = false;
let activeCompatLevel = 1600;
let completionItemsCache: { label: string; kind: string; insertText: string; detail: string }[] = [];

export function setDaxCompletionItems(items: { label: string; kind: string; insertText: string; detail: string }[]) {
  completionItemsCache = items;
}

export function setDaxModelCompatibilityLevel(compatLevel: number) {
  activeCompatLevel = compatLevel > 0 ? compatLevel : 1600;
}

export function registerTabularLanguages(monaco: typeof Monaco) {
  if (registered) return;
  registered = true;

  // Register DAX language
  monaco.languages.register({ id: 'dax' });
  monaco.languages.setMonarchTokensProvider('dax', {
    ignoreCase: true,
    keywords: [
      'VAR', 'RETURN', 'DEFINE', 'MEASURE', 'EVALUATE', 'ORDER', 'BY', 'START', 'AT',
      'ASC', 'DESC', 'IN', 'NOT', 'TRUE', 'FALSE', 'AND', 'OR', 'TABLE', 'COLUMN',
      'FUNCTION', 'VAL', 'EXPR', 'NUMERIC', 'STRING', 'INT64', 'DOUBLE', 'BOOLEAN',
      'FORMAT_STRING', 'DISPLAY_FOLDER', 'DESCRIPTION'
    ],
    tokenizer: {
      root: [
        [/--.*$/, 'comment'],
        [/\/\/.*$/, 'comment'],
        [/\/\*/, 'comment', '@comment'],
        [/'[^']*'/, 'type.identifier'],
        [/\[[^\]]*\]/, 'variable'],
        [/"([^"]|"")*"/, 'string'],
        [/\b\d+(\.\d+)?([eE][+-]?\d+)?\b/, 'number'],
        [/[<>!=&|+-/*^]+/, 'operator'],
        [/[A-Za-z_][\w.]*(?=\s*\()/, 'keyword.function'],
        [/[A-Za-z_]\w*/, {
          cases: {
            '@keywords': 'keyword',
            '@default': 'identifier'
          }
        }],
      ],
      comment: [
        [/[^/*]+/, 'comment'],
        [/\*\//, 'comment', '@pop'],
        [/[/*]/, 'comment']
      ]
    }
  });

  // Register Power Query M language
  monaco.languages.register({ id: 'powerquery' });
  monaco.languages.setMonarchTokensProvider('powerquery', {
    keywords: ['let', 'in', 'each', 'if', 'then', 'else', 'try', 'otherwise', 'true', 'false', 'null', 'meta', 'section', 'shared', 'and', 'or', 'not', 'as', 'is', 'type'],
    tokenizer: {
      root: [
        [/\/\/.*$/, 'comment'],
        [/\/\*/, 'comment', '@comment'],
        [/#"[^"]*"/, 'variable'],
        [/"([^"]|"")*"/, 'string'],
        [/\b\d+(\.\d+)?\b/, 'number'],
        [/[A-Za-z_][\w.]*(?=\s*\()/, 'keyword.function'],
        [/[A-Za-z_]\w*/, { cases: { '@keywords': 'keyword', '@default': 'identifier' } }],
      ],
      comment: [
        [/[^/*]+/, 'comment'],
        [/\*\//, 'comment', '@pop'],
        [/[/*]/, 'comment']
      ]
    }
  });

  // Register live DAX IntelliSense completion provider
  monaco.languages.registerCompletionItemProvider('dax', {
    triggerCharacters: ['[', '\'', '.', '('],
    provideCompletionItems: (model, position) => {
      const lineBefore = model.getLineContent(position.lineNumber).slice(0, position.column - 1);
      const word = model.getWordUntilPosition(position);

      // Detect active table[col] or [measure] prefix so accepting a suggestion never duplicates '[' or TableName
      const colPrefixMatch = lineBefore.match(/(?:'[^']*'|[A-Za-z_\u4e00-\u9fa5][\w\u4e00-\u9fa5]*)\[[^\]]*$/);
      const bracketPrefixMatch = !colPrefixMatch ? lineBefore.match(/\[[^\]]*$/) : null;
      const quotePrefixMatch = !colPrefixMatch && !bracketPrefixMatch ? lineBefore.match(/'[^']*$/) : null;

      const defaultRange = {
        startLineNumber: position.lineNumber,
        endLineNumber: position.lineNumber,
        startColumn: word.startColumn,
        endColumn: word.endColumn,
      };

      const colRange = colPrefixMatch
        ? {
            startLineNumber: position.lineNumber,
            endLineNumber: position.lineNumber,
            startColumn: position.column - colPrefixMatch[0].length,
            endColumn: position.column,
          }
        : null;

      const bracketRange = bracketPrefixMatch
        ? {
            startLineNumber: position.lineNumber,
            endLineNumber: position.lineNumber,
            startColumn: position.column - bracketPrefixMatch[0].length,
            endColumn: position.column,
          }
        : null;

      const quoteRange = quotePrefixMatch
        ? {
            startLineNumber: position.lineNumber,
            endLineNumber: position.lineNumber,
            startColumn: position.column - quotePrefixMatch[0].length,
            endColumn: position.column,
          }
        : null;

      const suggestions: Monaco.languages.CompletionItem[] = completionItemsCache.map((item) => {
        let range = defaultRange;
        if (colRange && item.kind === 'Column') {
          range = colRange;
        } else if (bracketRange && (item.kind === 'Measure' || item.insertText.startsWith('['))) {
          range = bracketRange;
        } else if (quoteRange && (item.kind === 'Table' || item.kind === 'Column')) {
          range = quoteRange;
        }

        const fnDoc = item.kind === 'Function' ? findDaxFunctionDoc(item.label) : undefined;

        return {
          label: item.label,
          kind: item.kind === 'Function'
            ? monaco.languages.CompletionItemKind.Function
            : item.kind === 'Measure'
              ? monaco.languages.CompletionItemKind.Method
              : item.kind === 'Table'
                ? monaco.languages.CompletionItemKind.Struct
                : monaco.languages.CompletionItemKind.Field,
          insertText: item.insertText,
          insertTextRules: item.insertText.includes('$1')
            ? monaco.languages.CompletionItemInsertTextRule.InsertAsSnippet
            : undefined,
          detail: fnDoc ? fnDoc.syntax : item.detail,
          documentation: fnDoc
            ? { value: `**${fnDoc.name}** (${fnDoc.returns})\n\n${fnDoc.summaryZh}\n\n*${fnDoc.summaryEn}*` }
            : undefined,
          range,
        };
      });

      // Append built-in & custom DAX code snippets compatible with current model CompatibilityLevel
      if (!colRange && !bracketRange && !quoteRange) {
        const allSnippets = [...loadCustomSnippets(), ...BUILTIN_DAX_SNIPPETS].filter(
          (s) => s.isCustom || s.minCompatLevel <= activeCompatLevel,
        );
        for (const snip of allSnippets) {
          suggestions.push({
            label: `${snip.prefix} — ${snip.titleZh}`,
            filterText: `${snip.prefix} ${snip.titleZh} ${snip.titleEn}`,
            kind: monaco.languages.CompletionItemKind.Snippet,
            insertText: snip.code,
            detail: `DAX Snippet (CL ${snip.minCompatLevel}+) · ${snip.titleEn}`,
            documentation: {
              value: `${snip.descZh}\n\n\`\`\`dax\n${snip.code}\n\`\`\``,
            },
            range: defaultRange,
          });
        }
      }

      return { suggestions };
    }
  });

  // Register rich hover documentation for built-in DAX functions
  monaco.languages.registerHoverProvider('dax', {
    provideHover: (model, position) => {
      const word = model.getWordAtPosition(position);
      if (!word) return null;
      const doc = findDaxFunctionDoc(word.word);
      if (!doc) return null;
      const parts: Monaco.IMarkdownString[] = [
        { value: `**\`${doc.syntax}\`**  _(${doc.returns} · CL ${doc.minCompatLevel}+)_` },
        { value: `${doc.summaryZh}\n\n*${doc.summaryEn}*` },
        { value: `**参数 / Params:** ${doc.paramsZh}` },
      ];
      if (doc.minCompatLevel > activeCompatLevel) {
        parts.push({ value: `> ⚠️ **兼容级别警告**：该函数需要 \`CL ${doc.minCompatLevel}+\`，高于当前模型兼容级别 \`CL ${activeCompatLevel}\`！` });
      }
      if (doc.pitfallZh) {
        parts.push({ value: `> 💡 ${doc.pitfallZh}` });
      }
      parts.push({ value: `\`\`\`dax\n${doc.example}\n\`\`\`` });
      return {
        range: {
          startLineNumber: position.lineNumber,
          endLineNumber: position.lineNumber,
          startColumn: word.startColumn,
          endColumn: word.endColumn,
        },
        contents: parts,
      };
    },
  });

  // Define crisp precision IDE dark theme
  monaco.editor.defineTheme('tabular-studio-dark', {
    base: 'vs-dark',
    inherit: true,
    rules: [
      { token: 'keyword', foreground: '56b6ff', fontStyle: 'bold' },
      { token: 'keyword.function', foreground: 'e5c07b' },
      { token: 'type.identifier', foreground: '7ee787' },
      { token: 'variable', foreground: 'a5d6ff' },
      { token: 'string', foreground: 'f2a365' },
      { token: 'number', foreground: 'd2a8ff' },
      { token: 'comment', foreground: '6e7681', fontStyle: 'italic' },
    ],
    colors: {
      'editor.background': '#0f1117',
      'editor.foreground': '#e6edf3',
      'editor.lineHighlightBackground': '#171b26',
      'editorLineNumber.foreground': '#4b5568',
      'editorLineNumber.activeForeground': '#9aa5b8',
      'editor.selectionBackground': '#2ea8ff33',
      'editorWidget.background': '#151821',
      'editorWidget.border': '#272c3d',
    },
  });
}
