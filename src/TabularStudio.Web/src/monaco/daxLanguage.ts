import type * as Monaco from 'monaco-editor';

let registered = false;
let completionItemsCache: { label: string; kind: string; insertText: string; detail: string }[] = [];

export function setDaxCompletionItems(items: { label: string; kind: string; insertText: string; detail: string }[]) {
  completionItemsCache = items;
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
      const word = model.getWordUntilPosition(position);
      const range = {
        startLineNumber: position.lineNumber,
        endLineNumber: position.lineNumber,
        startColumn: word.startColumn,
        endColumn: word.endColumn,
      };

      const suggestions: Monaco.languages.CompletionItem[] = completionItemsCache.map((item) => ({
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
        detail: item.detail,
        range,
      }));

      return { suggestions };
    }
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
