# New API Endpoints Reference

## Code Completion

### POST `/api/complete`
Get code completion suggestions for a given prefix.

**Request:**
```json
{
  "sessionId": "uuid",
  "prefix": "defin"
}
```

**Response:**
```json
{
  "items": [
    {
      "label": "define",
      "kind": "Keyword",
      "detail": "(define name value)",
      "documentation": "Syntax macro for defining variables",
      "sortIndex": 0
    },
    {
      "label": "define-syntax",
      "kind": "Keyword",
      "detail": "(define-syntax ...)",
      "documentation": "Syntax macro",
      "sortIndex": 1
    }
  ]
}
```

**Completion Kinds:**
- `"Function"` - Procedures and closures
- `"Variable"` - Values and variables
- `"Keyword"` - Macros and special forms

---

## Error Suggestions

### POST `/api/errors/suggest`
Get helpful suggestions for fixing an error message.

**Request:**
```json
{
  "sessionId": "uuid",
  "errorMessage": "'undefined-name' is not defined"
}
```

**Response:**
```json
{
  "suggestions": [
    {
      "suggestion": "Did you mean 'define-macro'?",
      "explanation": "The name 'define-macro' is defined in the current environment and may be what you intended.",
      "confidence": 0.92
    },
    {
      "suggestion": "Check for typos",
      "explanation": "Undefined variable errors usually result from typos. Verify the spelling of your symbol name.",
      "confidence": 0.75
    }
  ]
}
```

**Suggestion Confidence:**
- `0.95+` - Very likely suggestion (like for undefined → did you mean)
- `0.80-0.95` - Likely suggestion (like for arity/type errors)
- `0.50-0.80` - Generic suggestion (general error patterns)

---

## Library API

### GET `/api/library`
List and filter library entries.

**Query Parameters:**
- `category` (optional) - Filter by category (e.g., "Procedures", "Primitives", "Macros")
- `search` (optional) - Search term for name and documentation

**Examples:**
- `/api/library` - Get all entries
- `/api/library?category=Procedures` - Get procedures only
- `/api/library?search=string` - Search for "string" entries
- `/api/library?category=Primitives&search=length` - Combine filters

**Response:**
```json
{
  "entries": [
    {
      "name": "define",
      "category": "Procedures",
      "documentation": "Define a variable or procedure"
    }
  ],
  "categories": ["Procedures", "Primitives", "Macros"],
  "total": 42
}
```

### GET `/api/library/categories`
Get available library categories with entry counts.

**Response:**
```json
{
  "categories": [
    {
      "name": "Procedures",
      "count": 42
    },
    {
      "name": "Primitives", 
      "count": 156
    },
    {
      "name": "Macros",
      "count": 15
    }
  ]
}
```

---

## Profile Analysis

### POST `/api/profile/analyze`
Analyze a function profile to identify performance hotspots.

**Request:**
```json
{
  "profile": {
    "functions": [
      {
        "name": "fibonacci",
        "calls": 100,
        "inclusiveMs": 245.5,
        "children": []
      }
    ],
    "truncated": false
  }
}
```

**Response:**
```json
{
  "hotspots": [
    {
      "name": "fibonacci",
      "timePercentage": 42.5,
      "calls": 100,
      "avgTimeMs": 2.455
    },
    {
      "name": "helper-function",
      "timePercentage": 18.2,
      "calls": 500,
      "avgTimeMs": 0.09
    }
  ],
  "totalTimeMs": 578.3,
  "functionCount": 12,
  "coldFunctions": ["utility1", "utility2", "utility3"]
}
```

**Analysis Results:**
- **hotspots** - Functions consuming >5% of total time, sorted by percentage
- **totalTimeMs** - Sum of all function inclusive times
- **functionCount** - Total unique functions in profile
- **coldFunctions** - Functions called frequently (>100 times) but consuming <0.1% time each

---

## Integration Examples

### JavaScript - Fetch Completions
```javascript
const response = await fetch("/api/complete", {
  method: "POST",
  headers: { "Content-Type": "application/json" },
  body: JSON.stringify({
    sessionId: "my-session-id",
    prefix: "defi"
  })
});

const data = await response.json();
console.log(data.items); // Array of completion suggestions
```

### JavaScript - Get Error Suggestions
```javascript
const response = await fetch("/api/errors/suggest", {
  method: "POST",
  headers: { "Content-Type": "application/json" },
  body: JSON.stringify({
    sessionId: "my-session-id",
    errorMessage: "'undefined-var' is not defined"
  })
});

const data = await response.json();
// Display suggestions to user
data.suggestions.forEach(sugg => {
  console.log(`💡 ${sugg.suggestion}`);
  console.log(`   ${sugg.explanation}`);
});
```

### JavaScript - Filter Library
```javascript
// Get only procedures with "string" in name/docs
const response = await fetch(
  "/api/library?category=Procedures&search=string"
);
const data = await response.json();
console.log(`Found ${data.total} entries`);
```

### JavaScript - Analyze Profile
```javascript
const response = await fetch("/api/profile/analyze", {
  method: "POST",
  headers: { "Content-Type": "application/json" },
  body: JSON.stringify({ profile: profileData })
});

const analysis = await response.json();
console.log(`Top hotspot: ${analysis.hotspots[0].name}`);
console.log(`${analysis.hotspots[0].timePercentage.toFixed(1)}% of time`);
```

---

## Error Cases

### Common Error Responses

**Missing required parameters:**
```json
{
  "error": "prefix is required"
}
```

**Session not found:**
```json
{
  "error": "session not found"
}
```

**Session evaluating (can't get completions/symbols):**
```json
{
  "error": "session is evaluating"
}
```

**Bad profile data:**
```json
{
  "error": "profile is required"
}
```

---

## Performance Notes

### Completion
- Returns up to 50 matches by default
- Filtered by case-insensitive prefix matching
- Results sorted: exact matches first, then by length, then alphabetically
- Recommended debounce: 100-200ms for input events

### Error Suggestions
- Uses Levenshtein distance for fuzzy matching
- Finds up to 3 "did you mean" suggestions
- Instant response (no external calls)
- Confidence scores guide user priority

### Library
- All entries cached in `LibraryCatalog` singleton
- Category filtering done server-side
- Search supports partial matches
- Recommended cache: entries don't change during session

### Profile Analysis
- Flattens profile tree O(n) complexity
- Hotspot detection scans all functions
- Instant response for typical profiles
- Can handle profiles with 1000+ functions

---

## Status Codes

All endpoints return standard HTTP status codes:
- `200 OK` - Success
- `400 Bad Request` - Missing or invalid parameters
- `404 Not Found` - Session not found
- `409 Conflict` - Session is evaluating (can't perform operation)
- `500 Internal Server Error` - Unexpected error

---

## Rate Limiting

No rate limiting is currently implemented. For production deployment, consider:
- Throttling completion requests (debounce on client)
- Caching profile analyses
- Limiting library search frequency
- Adding session activity timeout

---

## Backward Compatibility

Existing endpoints remain unchanged:
- `/api/eval` - Evaluate expressions (enhanced with error suggestions)
- `/api/library` - Get all library entries (now with filters)
- `/api/symbols` - List session symbols (unchanged)
- `/api/session` - Create/get session (unchanged)

New endpoints are additive and don't affect existing functionality.
