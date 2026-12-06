# How Autocomplete Works - Detailed Explanation

## Overview
Autocomplete is a **client-server system** that provides intelligent code suggestions as you type. Here's the complete flow:

---

## 🎯 The Complete Flow

### 1️⃣ **User Types in the Editor**
```
User types: "defi"
```
- The browser detects keyboard input
- JavaScript code runs in real-time

### 2️⃣ **Frontend: Extract the Prefix**
**File:** `Lisp.Web/wwwroot/index.html` (lines 3058-3140)

**Function:** `async function updateSuggestions(editor)`

```javascript
async function updateSuggestions(editor) {
    const caret = editor.selectionStart;  // Get cursor position
    
    // Extract everything after the last space/paren/bracket back to cursor
    const prefix = /[^\s()[\]";'`,]*$/.exec(editor.value.slice(0, caret))[0];
    // Result: prefix = "defi"
    
    if (editor.selectionEnd !== caret || !prefix) {
        hideSuggestions();  // Hide if selection or no prefix
        return 0;
    }
```

**What it does:**
- Gets the cursor position
- Extracts text from the last special character (whitespace, parens, etc.) back to cursor
- Ignores selections or empty prefixes

### 3️⃣ **Frontend: Decide - API or Fallback**

```javascript
let allMatches = [];

if (sessionId && !busy) {
    try {
        // TRY: Fetch from server API
        const response = await post("/api/complete", { sessionId, prefix });
        
        if (response.items && Array.isArray(response.items)) {
            allMatches = response.items.map(item => ({
                label: item.label,        // "define"
                kind: item.kind,          // "Keyword"
                detail: item.detail,      // "(define name value)"
                text: item.label
            }));
        }
    } catch (error) {
        // FALLBACK: Use static completions from embedded list
        allMatches = completionMatches(editor.value, caret, 
                                       [...symbolNames], 
                                       completionUsage).map(label => ({
            label, 
            kind: "Variable",  // Generic kind
            text: label
        }));
    }
} else {
    // No session yet, use static only
    allMatches = completionMatches(...).map(...);
}
```

**Two scenarios:**
- ✅ **Has active session:** Try API call to get smart suggestions
- ❌ **No session or API fails:** Fallback to hardcoded static list

### 4️⃣ **Frontend: Send HTTP Request to Backend**

```
POST /api/complete
Content-Type: application/json

{
    "sessionId": "abc123def456",
    "prefix": "defi"
}
```

---

## 🔧 Backend Processing

### 5️⃣ **Backend: Receive Request**
**File:** `Lisp.Web/Program.cs` (line ~92)

```csharp
app.MapPost("/api/complete", (CompletionRequest request, LispSessionStore store) =>
{
    if (!store.TryGet(request.SessionId, out var session))
        return Results.NotFound(new { error = "session not found" });
    
    var completions = session.GetCompletions(request.Prefix);
    return completions is null
        ? Results.Conflict(new { error = "session is evaluating" })
        : Results.Ok(new CompletionResponse(completions));
});
```

**What happens:**
1. Look up the session by ID
2. Call `session.GetCompletions(prefix)` 
3. Return error if session evaluating (busy)
4. Return completions if available

### 6️⃣ **Backend: GetCompletions Method**
**File:** `Lisp.Web/Program.cs` (lines ~437-500)

```csharp
public CompletionItem[]? GetCompletions(string prefix)
{
    lock (_gate)  // Thread safety
    {
        LastUsedUtc = DateTime.UtcNow;
        
        if (_execution != null)
            return null;  // ❌ Don't complete if evaluating
        
        var items = new List<CompletionItem>();
        var env = _host.Program.InitEnv;  // Start from initial environment
        var prefixLower = prefix.ToLowerInvariant();  // "defi"
        var seen = new HashSet<string>(StringComparer.Ordinal);  // Dedup
```

**Step 1: Thread Safety & Validation**
- Acquire lock to prevent race conditions
- Skip if session is currently evaluating
- Initialize result list and dedup set

### 7️⃣ **Backend: Walk the Environment Chain**

```csharp
// ENVIRONMENT STRUCTURE:
// Global Env
//   ├─ define
//   ├─ define-macro
//   ├─ define-syntax
//   └─ ...
// 
// User Local Env (parent = Global)
//   ├─ my-var
//   └─ my-func
//
// Inner Local Env (parent = User Local)
//   └─ x

var visited = new HashSet<Env>(ReferenceEqualityComparer.Instance);

while (env != null && visited.Add(env))  // Walk up the chain
{
    foreach (var (sym, value) in env.table)  // For each symbol in this environment
    {
        var name = sym.ToString()!;
        
        // 1️⃣ FILTER BY PREFIX (case-insensitive)
        if (!name.StartsWith(prefixLower, StringComparison.OrdinalIgnoreCase))
            continue;  // "define" starts with "defi"? YES! Continue.
                       // "length" starts with "defi"? NO! Skip.
        
        // 2️⃣ SKIP DUPLICATES
        if (!seen.Add(name))
            continue;  // Already saw "define" in parent env? Skip.
        
        // 3️⃣ DETERMINE COMPLETION KIND & DETAIL
        var (kind, detail) = GetCompletionKind(name, value);
        // kind = "Keyword", detail = "(define name value)"
        
        // 4️⃣ GET DOCUMENTATION
        var doc = GetCompletionDocumentation(name, value);
        // doc = "Syntax macro for defining variables"
        
        // 5️⃣ ADD TO RESULTS
        items.Add(new CompletionItem(
            name,          // "define"
            kind,          // "Keyword"
            detail,        // "(define name value)"
            doc,           // "Syntax macro..."
            seen.Count     // Sort index
        ));
    }
    
    // MOVE TO PARENT ENVIRONMENT
    env = env is LocalEnvironment le 
        ? typeof(LocalEnvironment)
            .GetField("env", BindingFlags.NonPublic | BindingFlags.Instance)
            ?.GetValue(le) as Env
        : null;
}
```

**How it walks the environment chain:**
```
Starting at: User Local Env
├─ Check symbols: my-var, my-func
├─ Filter by "defi": NONE match
│
└─ Move to parent: Global Env
   ├─ Check symbols: define, define-macro, define-syntax, +, -, etc.
   ├─ Filter by "defi": 
   │  ✅ define         (matches)
   │  ✅ define-macro   (matches)
   │  ✅ define-syntax  (matches)
   │  ❌ +              (doesn't match)
   │  ❌ -              (doesn't match)
   │
   └─ Move to parent: null (end of chain)
```

### 8️⃣ **Backend: Determine Completion Kind**

```csharp
private static (string kind, string? detail) GetCompletionKind(string name, object value)
{
    // CHECK IF IT'S A MACRO
    var context = InterpreterContext.Current;
    if (context?.Macros.TryGetValue(Symbol.Create(name), out _) ?? false)
        return ("Keyword", null);  // "define" is a macro -> Keyword
    
    // CHECK VALUE TYPE
    return value switch
    {
        // CASE 1: Compiled closure
        VmClosure vc => ("Function", $"({name} ...)"),
        
        // CASE 2: Interpreted closure
        Closure c => ("Function", c.arity switch
        {
            < 0 => $"({name} . args)",      // Variadic: (append a . rest)
            0 => $"({name})",                // No args: (now)
            1 => $"({name} x)",              // 1 arg:  (car x)
            2 => $"({name} x y)",            // 2 args: (+ x y)
            3 => $"({name} x y z)",          // 3 args: (string-ref s i v)
            _ => $"({name} {string.Join(" ", 
                      Enumerable.Range(1, c.arity)
                                .Select(i => $"arg{i}"))})",
        }),
        
        // CASE 3: Regular value
        _ => ("Variable", null)
    };
}
```

**Examples:**
| Value | Kind | Detail |
|-------|------|--------|
| `(define-macro ...)` | Keyword | (Macro) |
| `(lambda (x) ...)` | Function | (name x) |
| `(lambda (x y) ...)` | Function | (name x y) |
| `123` | Variable | (null) |
| `"hello"` | Variable | (null) |

### 9️⃣ **Backend: Sort Results**

```csharp
// SORT STRATEGY: Most relevant first
var sorted = items
    .OrderByDescending(x => x.Label == prefix ? 1 : 0)  // Exact matches first
    .ThenBy(x => x.Label.Length)                        // Shorter names
    .ThenBy(x => x.Label, StringComparer.Ordinal)       // Alphabetical
    .Take(50)                                            // Limit to 50
    .ToArray();

// EXAMPLE SORTING for prefix "defi":
// 1. "defi"           (exact match) <- Would rank #1
// 2. "define"         (5 chars, starts with 'd')
// 3. "define-macro"   (12 chars)
// 4. "define-syntax"  (13 chars)
// ... (up to 50 items)
```

### 🔟 **Backend: Return Response**

```json
{
  "items": [
    {
      "label": "define",
      "kind": "Keyword",
      "detail": "(define name value)",
      "documentation": "Syntax macro for defining variables",
      "sortIndex": 1
    },
    {
      "label": "define-macro",
      "kind": "Keyword",
      "detail": null,
      "documentation": "Define a macro",
      "sortIndex": 2
    },
    {
      "label": "define-syntax",
      "kind": "Keyword",
      "detail": null,
      "documentation": "Syntax macro",
      "sortIndex": 3
    }
  ]
}
```

---

## 🎨 Frontend: Display Results

### 1️⃣ **Create Dropdown Elements**

```javascript
const matches = allMatches.slice(0, 30);  // Take top 30
hideSuggestions();
completion.replaceChildren();  // Clear old options

if (!matches.length) return 0;

for (const [index, match] of matches.entries()) {
    const option = new Option(match.text, match.text);
    option.id = `completion-option-${index}`;
    
    // Store metadata on the option
    option.dataset.kind = match.kind;        // "Keyword"
    option.dataset.detail = match.detail || "";  // "(define name value)"
    
    completion.add(option);  // Add to dropdown
}

completion.selectedIndex = 0;  // Highlight first option
```

**Result:**
```
┌─────────────────────────────────────┐
│ Completion Dropdown (selectbox)      │
├─────────────────────────────────────┤
│ ✓ define         [Keyword]           │
│   define-macro   [Keyword]           │
│   define-syntax  [Keyword]           │
│   display        [Function]          │
│   ...                                │
└─────────────────────────────────────┘
```

### 2️⃣ **Show Documentation Panel**

```javascript
function updateCompletionDisplay() {
    const selected = completion.options[completion.selectedIndex];
    if (!selected) return;
    
    // Format the display
    const kind = selected.dataset.kind;      // "Keyword"
    const detail = selected.dataset.detail;   // "(define name value)"
    const label = selected.text;              // "define"
    
    // Update documentation panel
    completionDoc.innerHTML = `
        <strong>${label}</strong>
        ${detail ? ` <span class="detail">${detail}</span>` : ''}
        <div class="kind">${kind}</div>
    `;
}
```

**Display:**
```
┌─────────────────────────────────┐
│ define (Keyword)                │
│ (define name value)             │
│                                 │
│ Syntax macro for defining       │
│ variables                       │
└─────────────────────────────────┘
```

### 3️⃣ **Handle User Input**

**Keyboard Navigation:**
```javascript
document.addEventListener("keydown", (event) => {
    if (completion.hidden) return;
    
    switch (event.key) {
        case "ArrowDown":
            event.preventDefault();
            const nextIndex = Math.min(
                completion.selectedIndex + 1,
                completion.options.length - 1
            );
            completion.selectedIndex = nextIndex;
            updateCompletionDisplay();
            break;
        
        case "ArrowUp":
            event.preventDefault();
            const prevIndex = Math.max(completion.selectedIndex - 1, 0);
            completion.selectedIndex = prevIndex;
            updateCompletionDisplay();
            break;
        
        case "Enter":
        case "Tab":
            event.preventDefault();
            const selected = completion.options[completion.selectedIndex];
            insertCompletion(selected.text);  // Insert and close
            break;
        
        case "Escape":
            hideSuggestions();
            break;
    }
});
```

### 4️⃣ **Insert Selection**

```javascript
function insertCompletion(text) {
    const { editor, start, end } = completionContext;
    
    // Replace from start of prefix to cursor with selected text
    editor.setRangeText(text, start, end, "end");
    
    hideSuggestions();
    editor.focus();
}
```

**Example:**
```
Before: "d|efi"  (cursor at |)
        "defi" gets replaced with "define"
After:  "define|"  (cursor after selection)
```

---

## 🔄 Real-World Example Flow

### User types: `(def`

```
1. User types 'd' → prefix = "d"
   updateSuggestions called
   
2. POST /api/complete
   { sessionId: "...", prefix: "d" }
   
3. Backend walks environment:
   ✅ define (matches "d")
   ✅ define-macro (matches "d")
   ✅ define-syntax (matches "d")
   ❌ display (wait, it matches too!)
   
4. Sort by exact, length, alpha:
   - "d" (exact) <- No, we're looking for "d" not "d"
   - "define" (5 chars)
   - "define-macro" (12 chars)
   - "define-syntax" (13 chars)
   - "display" (7 chars)
   
5. Backend response:
   [
     { label: "define", kind: "Keyword", detail: "(define name value)", ... },
     { label: "define-macro", kind: "Keyword", ... },
     { label: "define-syntax", kind: "Keyword", ... },
     { label: "display", kind: "Function", detail: "(display x)", ... }
   ]

6. Frontend displays dropdown
7. User presses Down arrow to select "define-macro"
8. User presses Enter
9. Text replaced: "(def" becomes "(define-macro"
```

---

## 🛡️ Error Handling

### API Fails
```javascript
try {
    const response = await post("/api/complete", { sessionId, prefix });
    // ... process response
} catch (error) {
    // FALLBACK TO STATIC COMPLETIONS
    allMatches = completionMatches(...).map(...);
}
```

**Result:** ✅ User still gets suggestions (just from hardcoded list)

### Session Evaluating
```csharp
if (_execution != null)
    return null;  // Can't complete while evaluating
```

**Frontend receives:**
```
{ error: "session is evaluating" }
```

**Result:** ✅ Falls back to static completions

### Session Not Found
```csharp
if (!store.TryGet(request.SessionId, out var session))
    return Results.NotFound(new { error = "session not found" });
```

**Result:** ✅ Falls back to static completions

---

## 📊 Performance Characteristics

| Aspect | Performance | Notes |
|--------|-------------|-------|
| **Prefix extraction** | O(n) where n = text length | Regex on slice |
| **Environment walk** | O(m) where m = total symbols | Traverses chain, visits each env once |
| **Filtering** | O(m) | Prefix check per symbol |
| **Sorting** | O(k log k) where k = matches | Only sorts matches, not all symbols |
| **Result size** | Max 50 items | Capped in backend |
| **API latency** | ~10-50ms typical | Network + processing |
| **Display update** | ~1-2ms | DOM manipulation |

---

## 🎯 Key Design Decisions

| Decision | Why |
|----------|-----|
| **API-first with static fallback** | Provides smart suggestions but never breaks |
| **Case-insensitive matching** | Users don't have to remember exact case |
| **Environment chain walking** | Correctly shows all in-scope symbols |
| **Top 50 items** | Prevents UI overload and performance issues |
| **Exact matches first** | Most likely what user wants |
| **Length then alphabetical** | Natural sorting for similar matches |
| **Thread-safe with lock** | Prevents race conditions with evaluation |
| **Dedup with HashSet** | Avoids showing duplicate symbols |

---

## 🔗 Related Features

- **Better Error Messages** - Uses similar symbol walking for fuzzy "did you mean?" suggestions
- **Library Browser** - Shows all available library functions
- **Symbol Display** - Shows all symbols in current environment

---

## 📚 Summary

**Autocomplete works in 3 phases:**

1. **Detection** - User types, frontend extracts prefix
2. **Search** - Backend walks environment chain, filters matches, sorts results
3. **Display** - Frontend shows dropdown with metadata, handles user selection

**Key insight:** The backend walks the **environment chain** (parent environments) to find all in-scope symbols, then returns them with metadata (kind, signature, documentation) so the frontend can display them nicely.

The API is **optional** - if it fails, autocomplete gracefully falls back to a static hardcoded list!
