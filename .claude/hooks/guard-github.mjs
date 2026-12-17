#!/usr/bin/env node
import { execFileSync } from 'node:child_process';

const RULES = '見 .claude/rules/issue-workflow.md';

function readStdin() {
  return new Promise((resolve) => {
    let data = '';
    process.stdin.setEncoding('utf8');
    process.stdin.on('data', (c) => (data += c));
    process.stdin.on('end', () => resolve(data));
  });
}

function splitSegments(command) {
  const segments = [];
  let current = '';
  let quote = null;
  for (let i = 0; i < command.length; i++) {
    const ch = command[i];
    if (quote) {
      if (ch === '\\' && quote === '"' && i + 1 < command.length) {
        current += ch + command[++i];
        continue;
      }
      if (ch === quote) quote = null;
      current += ch;
      continue;
    }
    if (ch === '"' || ch === "'") {
      quote = ch;
      current += ch;
      continue;
    }
    if (ch === ';' || ch === '\n' || ch === '|' || ch === '&' || ch === '(' || ch === ')') {
      segments.push(current);
      current = '';
      continue;
    }
    current += ch;
  }
  segments.push(current);
  return segments.map((s) => s.trim()).filter(Boolean);
}

function tokenize(segment) {
  const tokens = [];
  let current = '';
  let quote = null;
  let has = false;
  for (let i = 0; i < segment.length; i++) {
    const ch = segment[i];
    if (quote) {
      if (ch === '\\' && quote === '"' && i + 1 < segment.length) {
        current += segment[++i];
        continue;
      }
      if (ch === quote) quote = null;
      else current += ch;
      continue;
    }
    if (ch === '"' || ch === "'") {
      quote = ch;
      has = true;
      continue;
    }
    if (/\s/.test(ch)) {
      if (has || current) tokens.push(current);
      current = '';
      has = false;
      continue;
    }
    current += ch;
    has = true;
  }
  if (has || current) tokens.push(current);
  return tokens;
}

function stripPrefix(tokens) {
  let i = 0;
  while (i < tokens.length) {
    const t = tokens[i];
    if (/^[A-Za-z_][A-Za-z0-9_]*=/.test(t)) i++;
    else if (['env', 'command', 'exec', 'sudo', 'time', 'nohup', 'xargs'].includes(t)) i++;
    else break;
  }
  return tokens.slice(i);
}

function baseName(t) {
  return t.split(/[\\/]/).pop().replace(/\.exe$/i, '');
}

function checkGh(args) {
  const sub = args[0];
  if (sub !== 'api') {
    return { decision: 'deny', reason: `禁止使用 gh ${sub ?? ''}：GitHub 操作一律使用 REST（gh api）。${RULES}` };
  }
  const rest = args.slice(1);
  const path = rest.find((t) => !t.startsWith('-') && !isOptionValue(rest, t));
  if (!path || path === 'graphql' || /(^|\/)graphql$/.test(path)) {
    return { decision: 'deny', reason: `禁止使用 GraphQL：GitHub 操作一律使用 REST（gh api）。${RULES}` };
  }
  return null;
}

const VALUE_OPTS = new Set(['-X', '--method', '-f', '--raw-field', '-F', '--field', '-H', '--header', '--input', '-q', '--jq', '-t', '--template', '--hostname', '--cache', '-p', '--preview']);

function isOptionValue(args, token) {
  const idx = args.indexOf(token);
  return idx > 0 && VALUE_OPTS.has(args[idx - 1]);
}

function currentBranch(cwd) {
  try {
    return execFileSync('git', ['rev-parse', '--abbrev-ref', 'HEAD'], { cwd, encoding: 'utf8' }).trim();
  } catch {
    return null;
  }
}

function checkGitPush(args, cwd) {
  const opts = args.filter((t) => t.startsWith('-'));
  const positional = args.filter((t) => !t.startsWith('-'));
  const force = opts.some((t) => t === '-f' || t === '--force' || t.startsWith('--force-with-lease') || t === '--force-if-includes' || (/^-[a-zA-Z]+$/.test(t) && t.includes('f')));
  const refspecs = positional.slice(1);
  if (force || refspecs.some((r) => r.startsWith('+'))) {
    return { decision: 'deny', reason: '禁止 force push。push 被拒絕時，先 fetch 再 merge 遠端的 commit。' };
  }
  const toMain = (r) => {
    const dst = r.includes(':') ? r.split(':').pop() : r;
    return dst === 'main' || dst === 'refs/heads/main';
  };
  if (refspecs.some(toMain)) {
    return { decision: 'deny', reason: '禁止直接 push 到 main，請 push 到工作 branch 並開 PR。' };
  }
  if (refspecs.length === 0 && !opts.some((t) => t === '--all' || t === '--mirror' || t === '--tags')) {
    if (currentBranch(cwd) === 'main') {
      return { decision: 'deny', reason: '目前在 main，禁止直接 push 到 main，請切到工作 branch。' };
    }
  }
  if (opts.includes('--all') || opts.includes('--mirror')) {
    return { decision: 'deny', reason: '禁止 --all／--mirror push（會一併 push main）。' };
  }
  return null;
}

function checkGit(args, cwd) {
  let i = 0;
  while (i < args.length && args[i].startsWith('-')) {
    i += ['-C', '-c', '--git-dir', '--work-tree'].includes(args[i]) ? 2 : 1;
  }
  if (args[i] !== 'push') return null;
  return checkGitPush(args.slice(i + 1), cwd);
}

function evaluate(command, cwd) {
  for (const segment of splitSegments(command)) {
    const tokens = stripPrefix(tokenize(segment));
    if (tokens.length === 0) continue;
    const name = baseName(tokens[0]);
    let result = null;
    if (name === 'gh') result = checkGh(tokens.slice(1));
    else if (name === 'git') result = checkGit(tokens.slice(1), cwd);
    if (result) return result;
  }
  return null;
}

const input = JSON.parse((await readStdin()) || '{}');
const command = input?.tool_input?.command ?? '';
const result = evaluate(command, input?.cwd || process.cwd());
if (result) {
  process.stdout.write(
    JSON.stringify({
      hookSpecificOutput: {
        hookEventName: 'PreToolUse',
        permissionDecision: result.decision,
        permissionDecisionReason: result.reason,
      },
    }),
  );
}
