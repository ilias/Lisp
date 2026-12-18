# Lisp Examples and Capability Cookbook

This page is a practical tour of Lisp for .NET. The examples use normal
Scheme-style syntax and are intended to run in the REPL, through `--eval`, or
from a `.ss` file.

## Running Examples

Start the interactive interpreter:

```sh
dotnet run
```

Evaluate one expression:

```sh
dotnet run -- --eval "(+ 1 2 3)"
dotnet run -- --eval "(map (lambda (x) (* x x)) '(1 2 3 4))"
```

Run a script or the regression suite:

```sh
dotnet run examples.ss
dotnet run tests.ss
```

Build and run the web interface:

```sh
dotnet run --project Lisp.Web
```

The examples below use comments beginning with `;` for expected results.

---

## Literals and Basic Values

Lisp has exact integers, rational numbers, inexact doubles, strings, symbols,
booleans, characters, lists, vectors, and complex numbers.

```scheme
42
-17
1/3
3.14159
#t
#f
"hello"
'alpha
#\a
```

Quotes prevent evaluation:

```scheme
'(red green blue)       ; => (red green blue)
(quote (1 2 3))         ; => (1 2 3)
(symbol? 'red)          ; => #t
(string? "red")         ; => #t
(number? 42)            ; => #t
```

### Quasiquotation

Backquote builds a list template; comma evaluates one expression, and `,@`
splices the elements of a list into the result:

```scheme
(let ((name 'Ada) (scores '(8 9 10)))
  `(student ,name scores ,@scores))
; => (student Ada scores 8 9 10)

`(1 ,(+ 1 1) ,@(list 3 4)) ; => (1 2 3 4)
```

Characters use `#\name` or `#\x` syntax:

```scheme
(char? #\a)
(char->integer #\A)     ; => 65
(integer->char 65)      ; => #\A
(char-upcase #\a)       ; => #\A
```

---

## Arithmetic and the Numeric Tower

### Exact arithmetic

```scheme
(+ 1 2 3 4)             ; => 10
(- 20 3)                ; => 17
(* 6 7)                 ; => 42
(/ 1 3)                 ; => 1/3
(quotient -7 2)         ; => -3
(remainder -7 2)        ; => -1
(modulo -7 2)           ; => 1
(gcd 30 48)             ; => 6
(lcm 6 8)               ; => 24
(min 8 3 12)            ; => 3
(max 8 3 12)            ; => 12
```

Integer division and exact rational arithmetic remain exact:

```scheme
(+ 1/3 1/6)             ; => 1/2
(* 3 1/3)               ; => 1
(/ 2/3 1/2)             ; => 4/3
(expt 2 -3)             ; => 1/8
(numerator 3/4)         ; => 3
(denominator 3/4)       ; => 4
```

Convert between exact and inexact values:

```scheme
(exact->inexact 1/3)
(inexact->exact 0.5)    ; => 1/2
(todouble 10)           ; => 10.0
(tointeger 10.75)       ; => 10
```

### Powers and roots

```scheme
(expt 2 10)             ; => 1024
(** 2 10)               ; => 1024
(^ 2 10)                ; => 1024
(square 12)             ; => 144
(sqrt 81)               ; => 9.0
(expt 27 1/3)           ; => 3
```

Define a cube-root helper that handles negative values too:

```scheme
(define (cube-root x)
  (if (< x 0)
      (- (expt (- x) 1/3))
      (expt x 1/3)))

(cube-root 27)          ; => 3
(cube-root -8)          ; => -2
```

### Common math functions

```scheme
(abs -12)               ; => 12
(exp 1)                 ; => 2.718281828...
(log E)                 ; => 1.0
(log10 100)             ; => 2.0
(sin (/ PI 2))          ; => 1.0
(cos 0)                 ; => 1.0
(tan (/ PI 4))          ; => ~1.0
(atan2 1 1)             ; => ~0.785398
```

Constants include `PI`, `E`, `TAU`, `PHI`, `SQRT2`, `SQRT3`, `LN2`, and `LN10`.

```scheme
PI
E
TAU
PHI
```

### Rounding and numeric predicates

```scheme
(floor 7/2)             ; => 3
(ceiling 7/2)           ; => 4
(truncate -7/2)         ; => -3
(round 3/2)             ; => 2

(even? 8)               ; => #t
(odd? 7)                ; => #t
(isPrime 97)            ; => #t
(finite? 10.0)          ; => #t
(infinite? (/ 1.0 0.0)) ; => #t
(nan? (sqrt -1.0))      ; => #t
```

### Bitwise operations

```scheme
(bit-and 12 10)         ; => 8
(bit-or 12 10)          ; => 14
(bit-xor 12 10)         ; => 6
(bit-not 5)             ; => -6
(arithmetic-shift 1 8)  ; => 256
(arithmetic-shift 16 -2); => 4
```

### Radices and number formatting

```scheme
(number->string 255)       ; => "255"
(number->string 255 16)    ; => "FF"
(number->string 42 2)      ; => "101010"
(string->number "101010" 2); => 42
(string->number "3.25")    ; => 3.25
```

Large integers use arbitrary-precision `BigInteger` values:

```scheme
(expt 2 100)
; => 1267650600228229401496703205376
```

### Complex numbers

```scheme
3+4i
-2-0.5i
+i
-i

(make-rectangular 3 4)
(make-polar 5 (/ PI 4))
(real-part 3+4i)        ; => 3.0
(imag-part 3+4i)        ; => 4.0
(magnitude 3+4i)        ; => 5.0
(angle 1+1i)            ; => ~0.785398

(+ 1+2i 3+4i)           ; => 4.+6.i
(* 1+2i 1+2i)           ; => -3.+4.i
(expt +i 2)             ; => -1.+0.i
```

---

## Variables, Functions, and Closures

Use `define` for values and procedures:

```scheme
(define greeting "Hello")
(define (add3 x) (+ x 3))

greeting
(add3 10)
```

Create a procedure with `lambda`:

```scheme
(define square
  (lambda (x)
    (* x x)))

(square 9)
```

Lambdas can capture local state:

```scheme
(define make-counter
  (lambda ()
    (let ((next 0))
      (lambda ()
        (let ((value next))
          (set! next (+ next 1))
          value)))))

(define counter (make-counter))
(counter)               ; => 0
(counter)               ; => 1
(counter)               ; => 2
```

Variadic procedures use rest arguments:

```scheme
(define (sum . values)
  (apply + values))

(sum 1 2 3 4)
```

Higher-order composition:

```scheme
(define add1 (lambda (x) (+ x 1)))
(define twice (lambda (f x) (f (f x))))

(twice add1 10)         ; => 12
```

Function combinators combine existing procedures:

```scheme
((compose (lambda (x) (* x x))
          (lambda (x) (+ x 1)))
 4)
; => 25

(filter (negate even?) '(1 2 3 4 5))
; => (1 3 5)
```

Dispatch on argument count with `case-lambda`:

```scheme
(define describe
  (case-lambda
    (() "no arguments")
    ((x) (list 'one x))
    ((x y) (list 'two (+ x y)))
    (args (list 'many (length args)))))

(describe)
(describe 7)
(describe 3 4)
(describe 1 2 3)
```

### Local bindings and recursion

`let` evaluates its initializers in the outer scope; `let*` makes each binding
available to the next initializer. Use `letrec` for recursive local procedures.

```scheme
(let ((x 10))
  (let ((x 2) (y x))
    (list x y)))                    ; => (2 10)

(let* ((x 2) (y (+ x 3)))
  (* x y))                         ; => 10

(letrec ((fact (lambda (n)
                 (if (= n 0) 1 (* n (fact (- n 1)))))))
  (fact 5))                         ; => 120
```

Mutually recursive local procedures can call one another:

```scheme
(letrec ((even-local
          (lambda (n)
            (if (= n 0) #t (odd-local (- n 1)))))
         (odd-local
          (lambda (n)
            (if (= n 0) #f (even-local (- n 1))))))
  (even-local 10))
; => #t
```

### Partial application

`cut` and `cute` create procedures with `<>` marking arguments supplied later:

```scheme
(map (cut + <> 1) '(1 2 3))        ; => (2 3 4)
((cut list 1 <> 3) 2)               ; => (1 2 3)
(map (cute * <> 10) '(1 2 3))      ; => (10 20 30)
```

### Lambda shorthand

The backslash form is a compact lambda:

```scheme
\x.(* x x)                         ; exactly equivalent to (lambda (x) (* x x))
\x,y.(+ x y)                       ; exactly equivalent to (lambda (x y) (+ x y))

(\x.(* x x) 5)                     ; => 25
(\x,y.(+ x y) 3 4)                 ; => 7
```

Bind shorthand lambdas to names:

```scheme
(define square-short \x.(* x x))
(define add-short \x,y.(+ x y))

(square-short 9)                    ; => 81
(add-short 3 4)                     ; => 7
```

Shorthand lambdas are ordinary lambdas and work with higher-order procedures:

```scheme
(map \x.(* x x) '(1 2 3))
; => (1 4 9)

(filter \x.(= (remainder x 2) 0) '(1 2 3 4))
; => (2 4)

(foldl \x,y.(+ x y) 0 '(1 2 3 4 5))
; => 15
```

Wrapped and nested shorthand lambdas are also supported:

```scheme
((\x.(+ x 1)) 3)                    ; => 4
((\x,y.(+ x y)) 1 2)                ; => 3

((\x.\y.(+ x y) 3) 4)               ; => 7
(let ((add \x.\y.(+ x y)))
  ((add 4) 5))                      ; => 9
```

Enable automatic currying with `(carry #t)` for single-call chaining such as
the following, then restore the default with `(carry #f)`:

```scheme
(carry #t)
(\x.\y.\z.(+ x y z) 1 2 3)         ; => 6
(carry #f)
```

---

## Branching and Iteration

### `if`

```scheme
(define (sign x)
  (if (< x 0)
      'negative
      'non-negative))

(sign -4)
```

### `cond`

```scheme
(define (temperature-kind c)
  (cond
    ((< c 0) 'freezing)
    ((< c 18) 'cool)
    ((< c 30) 'warm)
    (else 'hot)))

(temperature-kind 22)
```

### `case`

```scheme
(case 'b
  ((a c) 'first-group)
  ((b d) 'second-group)
  (else 'unknown))
```

### Short-circuit boolean operations

```scheme
(and (number? 2) (> 2 1) #t)
(or #f #f 'found)
(not #f)
```

### Named and local loops

```scheme
(let loop ((n 5) (total 0))
  (if (= n 0)
      total
      (loop (- n 1) (+ total n))))
```

This returns `15`.

```scheme
(do ((i 0 (+ i 1))
     (total 0 (+ total i)))
    ((= i 6) total))
```

This also returns `15`.

### `while` and `until`

```scheme
(let ((i 0) (total 0))
  (while (< i 5)
    (set! total (+ total i))
    (set! i (+ i 1)))
  total)                            ; => 10

(let ((i 0))
  (until (= i 3)
    (set! i (+ i 1)))
  i)                                ; => 3
```

### Infix arithmetic

Brace syntax is useful for mathematical expressions:

```scheme
{1 + 2 * 3}             ; => 7
{(square 5) - 9}        ; => 16
{20 / 5}                ; => 4
{3 ** 5}                ; => 243
{2 + 18 / 3}            ; => 8
{(1 + 2) * 3}           ; => 9
{1 + 2 < 2 * 2}         ; => #t
```

Infix expressions can contain variables, prefix calls, and nested braces:

```scheme
(let ((x-y 5)) {x-y + 1/2})       ; => 11/2
{(abs -3) * 2}                     ; => 6
(+ 1 {2 * 3})                      ; => 7
{1 + {2 * 3}}                      ; => 7
{((lambda (n) (* n n)) 3) + 1}     ; => 10
```

Operators are already registered at their standard precedences. With numeric
library loading, `+` and `-` bind at precedence 1, `*` and `/` at 2, and `**`
and `^` at 3. Higher precedence binds more tightly, and equal-precedence
operators associate left to right.

Register a procedure name as an infix operator for the current session:

```scheme
(define (combine a b)
  (+ (* a 10) b))

(infix! 'combine 2)
{1 combine 2}                       ; => 12
{1 + 2 combine 3 * 2}               ; => 47
```

Registrations take effect for expressions parsed after the registration. Put the
`infix!` call and the later brace expressions in separate top-level forms or in
the same script.

In the REPL, the equivalent registration command is:

```text
:infix modulo 2
```

Then use:

```scheme
{10 modulo 3}                       ; => 1
```

Use `(and {1 < 2} {2 < 3})` instead of chaining comparisons.

---

## Lists and Pairs

Create lists:

```scheme
(list 1 2 3)
'(1 2 3)
[1..5]
(range-step 1 10 2)
(range-step 10 1 -2)
```

### Range shorthand

The reader shorthand `[start..end]` creates an inclusive integer range:

```scheme
[1..5]                              ; => (1 2 3 4 5)
[5..5]                              ; => (5)
[-3..2]                             ; => (-3 -2 -1 0 1 2)
[5..3]                              ; => ()
```

Use `range` for the procedure form and `range-step` when a custom step is needed:

```scheme
(range 1 5)                         ; => (1 2 3 4 5)
(range-step 1 10 2)                 ; => (1 3 5 7 9)
(range-step 10 1 -3)                ; => (10 7 4 1)
```

Ranges work directly with sequence procedures:

```scheme
(map square [1..5])                 ; => (1 4 9 16 25)
(filter even? [1..10])              ; => (2 4 6 8 10)
(apply + [1..10])                   ; => 55
```

Inspect and combine:

```scheme
(car '(a b c))          ; => a
(cdr '(a b c))          ; => (b c)
(cons 'a '(b c))        ; => (a b c)
(append '(1 2) '(3 4))  ; => (1 2 3 4)
(length '(a b c))       ; => 3
(reverse '(1 2 3))      ; => (3 2 1)
(list-ref '(a b c) 1)   ; => b
(list-tail '(a b c) 2)  ; => (c)
```

Dotted pairs remain available:

```scheme
'(a b . c)
(cdr '(a b . c))        ; => c
(pair? '(a b))
```

Association lists:

```scheme
(define contacts
  '((alice . "555-0100")
    (bob . "555-0200")))

(assoc 'alice contacts)
(assq 'bob contacts)
(cdr (assoc 'bob contacts))
```

Mapping and filtering:

```scheme
(map (lambda (x) (* x x)) '(1 2 3 4))
(filter even? '(1 2 3 4 5 6))
(remove odd? '(1 2 3 4 5 6))
(fold-left + 0 '(1 2 3 4))
(fold-right cons '() '(1 2 3))
```

Build a sequence by unfolding a seed:

```scheme
(unfold
  (lambda (n) (> n 5))
  identity
  (lambda (n) (+ n 1))
  1)
; => (1 2 3 4 5)
```

Sorting:

```scheme
(sort '(3 1 4 1 5) <)
(sort-by string-length '("banana" "fig" "apple"))
```

Partitioning:

```scheme
(partition even? '(1 2 3 4 5))
```

With multiple values:

```scheme
(call-with-values
  (lambda ()
    (partition even? '(1 2 3 4 5)))
  list)
; => ((2 4) (1 3 5))
```

Search and set operations:

```scheme
(member 3 '(1 2 3 4))
(memv 3 '(1 2 3 4))
(union '(1 2 3) '(3 4 5))
(intersection '(1 2 3) '(3 4 5))
```

### Set comprehensions

`set-of` builds a list from generators, optional bindings, and predicates:

```scheme
(set-of x (x in '(1 2 3 4)) (even? x))
; => (2 4)

(set-of (list x y) (x in '(1 2 3)) (y is (* x x)))
; => ((1 1) (2 4) (3 9))

(set-of (list x y) (x in '(a b)) (y in '(1 2)))
; => ((a 1) (a 2) (b 1) (b 2))
```

### Useful list transformations

Combine filtering and mapping in one pass:

```scheme
(filter-map
  (lambda (x)
    (if (even? x) (* x x) #f))
  '(1 2 3 4 5))
; => (4 16)
```

Find a position, remove all duplicate values, or zip multiple lists:

```scheme
(list-index even? '(1 3 4 5))           ; => 2
(delete-duplicates '(a b a c b))        ; => (a b c)
(zip '(Ada Bob Cy) '(31 27 40))
; => ((Ada 31) (Bob 27) (Cy 40))
```

SRFI-1 set operations compare lists according to a caller-supplied predicate:

```scheme
(lset-union equal? '(1 2 3) '(3 4 5))
; => (1 2 3 4 5)

(lset-intersection equal? '(1 2 3) '(2 3 4))
; => (2 3)

(lset-difference equal? '(1 2 3) '(2 3))
; => (1)
```

---

## Strings

Basic operations:

```scheme
(string-length "hello")         ; => 5
(string-append "hello" " " "world")
(substring "hello" 1 4)         ; => "ell"
(string-upcase "Hello")
(string-downcase "Hello")
(string-reverse "stressed")
```

Predicates and comparisons:

```scheme
(string=? "Hello" "Hello")
(string-ci=? "Hello" "hello")
(string-prefix? "he" "hello")
(string-suffix? "lo" "hello")
(string-empty? "")
(string-contains "scheme" "chem")
```

Padding and replacement:

```scheme
(string-pad "hi" 5)             ; => "   hi"
(string-pad-right "hi" 5)       ; => "hi   "
(string-replace "hello" "XY" 1 3)
```

Convert between strings and sequences:

```scheme
(string->list "abc")
(list->string '(#\a #\b #\c))
(string->vector "abc")
(vector->string (vector #\a #\b #\c))
```

Parse and format:

```scheme
(string->number "42")
(string->number "1.25")
(number->string 255 16)
(number->scientific-string 12345.0)
(format "Hello, ~A!" "Lisp")
```

---

## Vectors

```scheme
(define v (vector 10 20 30))

(vector-length v)
(vector-ref v 1)        ; => 20
(vector-set! v 1 25)
(vector->list v)
(list->vector '(a b c))
(make-vector 5 'x)
```

Vector operations:

```scheme
(vector-append (vector 1 2) (vector 3 4))
(vector-copy (vector 1 2 3))
(vector-fill! (make-vector 4) 7)
(vector-for-each display (vector "a" "b" "c"))
```

---

## Hash Tables

Create and mutate a hash table:

```scheme
(define ht (make-hash-table))

(hash-table-set! ht 'name "Alice")
(hash-table-set! ht 'age 30)
(hash-table-ref ht 'name)
(hash-table-ref/default ht 'missing "unknown")
(hash-table-size ht)
(hash-table-exists? ht 'age)
(hash-table-delete! ht 'age)
(hash-table-size ht)
```

Associative-list conversion:

```scheme
(define people
  (alist->hash-table
    '((alice . 31)
      (bob . 27))))

(hash-table-ref people 'alice)
(hash-table->alist people)
```

Updating and walking:

```scheme
(define scores (alist->hash-table '((Ada . 10))))

(hash-table-update!/default scores 'Ada (lambda (n) (+ n 5)) 0)
(hash-table-update!/default scores 'Lin (lambda (n) (+ n 1)) 0)
(hash-table-ref scores 'Lin)

(hash-table-for-each
  scores
  (lambda (name score)
    (display name)
    (display ": ")
    (writeline score)))
```

Copy and merge:

```scheme
(define copy (hash-table-copy people))
(hash-table-merge! copy (alist->hash-table '((carol . 40))))
(hash-table-ref copy 'carol)
```

---

## Records

The R7RS-style `define-record-type` form creates typed constructor, predicate,
accessor, and mutator procedures.

```scheme
(define-record-type <point>
  (make-point x y)
  point?
  (x point-x)
  (y point-y set-point-y!))

(define p (make-point 3 4))
(point? p)
(point-x p)
(point-y p)
(set-point-y! p 99)
(point-y p)
```

An accessor can return a nested structure or method-like lambda, depending on
the data stored in the record.

The older general record macro is also available:

```scheme
(record define <person> (name "Unknown") (age 0))
(record bob new <person>)
(record bob ! name "Bob")
(record bob ! age 42)
(record bob name)
(record bob age)
```

---

## Multiple Values

Return more than one value with `values`:

```scheme
(call-with-values
  (lambda () (values 10 20))
  (lambda (a b) (+ a b)))
```

This returns `30`.

```scheme
(call-with-values
  (lambda () (values 10 20 30))
  list)
; => (10 20 30)
```

The same values can be bound with `let-values`:

```scheme
(let-values (((q r) (values 7 3)))
  (+ (* q 10) r))
; => 73
```

`let*-values` evaluates and binds each producer sequentially:

```scheme
(let*-values (((a b) (values 10 20))
              ((total) (+ a b)))
  (list a b total))
; => (10 20 30)
```

`receive` provides another way to bind values:

```scheme
(receive (q r) (exact-integer-sqrt 17)
  (list q r))                       ; => (4 1)

(receive all (values 1 2 3)
  all)                              ; => (1 2 3)
```

Integer square roots return quotient and remainder:

```scheme
(call-with-values
  (lambda () (exact-integer-sqrt 14))
  list)
; => (3 5)
```

`partition`, `span`, and `break` can also produce two values:

```scheme
(call-with-values
  (lambda () (span positive? '(1 2 -1 3)))
  list)
; => ((1 2) (-1 3))

(call-with-values
  (lambda () (break even? '(1 3 2 4)))
  list)
; => ((1 3) (2 4))
```

---

## Delayed Evaluation

```scheme
(define promise
  (delay
    (begin
      (display "computed")
      (+ 40 2))))

(force promise)
(force promise)
```

Memoizing closure example:

```scheme
(define lazy
  (lambda (thunk)
    (let ((value #f) (ready #f))
      (lambda ()
        (if (not ready)
            (begin
              (set! value (thunk))
              (set! ready #t)))
        value))))

Memoized promises can also represent an infinite stream:

```scheme
(define naturals
  (let next ((n 1))
    (delay (cons n (next (+ n 1))))))

(car (force naturals))
; => 1

(let ((second (cdr (force naturals))))
  (car (force second)))
; => 2

(let* ((second (cdr (force naturals)))
       (third (cdr (force second))))
  (car (force third)))
; => 3
```

The stream is produced one element at a time; later elements are not evaluated
until `cdr` and `force` reach them.

---

## Macros

### `syntax-rules`

```scheme
(define-syntax when
  (syntax-rules ()
    ((_ test body ...)
     (if test (begin body ...) #f))))

(when (> 5 2)
  (display "five is larger"))
```

`unless`:

```scheme
(define-syntax unless
  (syntax-rules ()
    ((_ test body ...)
     (if (not test) (begin body ...) #f))))

(unless (= 1 2)
  'safe)
```

### `let-syntax`

```scheme
(let-syntax
    ((swap
      (syntax-rules ()
        ((_ a b) (let ((tmp a))
                   (set! a b)
                   (set! b tmp))))))
  (let ((x 1) (y 2))
    (swap x y)
    (list x y)))
```

Macros receive syntax before evaluation and can transform the structure of an
expression before the interpreter executes it.

---

## Modules and Libraries

Define a library, then import selected exports under distinct names. Enter
these as separate top-level forms, in order:

```scheme
(define-library (cookbook math)
  (export cookbook-square cookbook-double)
  (begin
    (define (cookbook-square x) (* x x))
    (define (cookbook-double x) (+ x x))))

(import '(only (cookbook math) cookbook-square))
(cookbook-square 5)                 ; => 25

(import '(rename (only (cookbook math) cookbook-double)
                 (cookbook-double double-it)))
(double-it 7)                       ; => 14

(import '(prefix (cookbook math) math:))
(math:cookbook-square 6)            ; => 36
```

An import that conflicts with an existing binding raises an error; use `rename`
or `prefix` to avoid collisions. See [module examples](reference.md#module-examples)
for the legacy module API and additional import sets.

---

## Exception Handling

The `try` form evaluates an expression and, on failure, evaluates a fallback:

```scheme
(try (/ 1 0) 'division-failed)
```

Raise a custom error:

```scheme
(try
  (error "invalid input" 42)
  'caught)
```

### Structured exceptions

`guard` tests a raised value against clauses; `error` creates an error object
whose message and irritants can be inspected:

```scheme
(guard (e ((error-object? e) (error-object-message e))
          (else "unknown error"))
  (error "bad value" 42))
; => "bad value"

(with-exception-handler
  (lambda (e) (error-object-irritants e))
  (lambda () (error "bad values" 1 2)))
; => (1 2)

(with-exception-handler
  (lambda (e) e)
  (lambda () (raise 'not-ready)))
; => not-ready
```

Throw and catch a tagged Scheme value:

```scheme
(try
  (begin
    (throw 'stop 42)
    'unreachable)
  'caught)
```

Continuations can be used for control flow:

```scheme
(call/cc
  (lambda (exit)
    (for-each
      (lambda (n)
        (if (= n 3)
            (exit 'found-three)
            n))
      '(1 2 3 4))))
```

This exits immediately with `'found-three`.

### `dynamic-wind`

```scheme
(let ((log '()))
  (dynamic-wind
    (lambda ()
      (set! log (cons 'before log)))
    (lambda ()
      (set! log (cons 'during log)))
    (lambda ()
      (set! log (cons 'after log))))
  (reverse log))
```

---

## Dynamic Parameters

Parameters hold values that `parameterize` temporarily changes for the dynamic
extent of its body. The previous value is restored even if the body raises an
exception.

```scheme
(let ((indent (make-parameter 0)))
  (list (indent)
        (parameterize ((indent 4))
          (list (indent)
                (parameterize ((indent 8)) (indent))
                (indent)))
        (indent)))
; => (0 (4 8 4) 0)

(let ((indent (make-parameter 0)))
  (try (parameterize ((indent 4)) (error "stop")) 'caught)
  (indent))                         ; => 0
```

---

## Continuation Generators

`make-generator` converts a continuation body into a zero-argument procedure:

```scheme
(define countdown
  (make-generator
    (lambda (yield)
      (yield 3)
      (yield 2)
      (yield 1)
      'done)))

(countdown)             ; => 3
(countdown)             ; => 2
(countdown)             ; => 1
(countdown)             ; => done
```

`call/cc-full` provides a reentrant continuation. Each call to the yielded
continuation resumes the suspended body:

```scheme
(define resumed #f)

(call/cc-full
  (lambda (continue)
    (set! resumed continue)
    (continue 'first)
    (continue 'second)
    'finished))
; => first

(resumed #f)            ; => second
(resumed #f)            ; => finished
```

---

## Random Numbers and Unification

Random integers are in the half-open interval `[0, n)`. Seed the generator
when repeatable sequences are useful:

```scheme
(random-seed! 42)
(random-integer 6)                  ; => an integer from 0 to 5
(random-real)                       ; => a number from 0.0 up to, but not including, 1.0
(random-choice '(rock paper scissors))
(random-shuffle '(1 2 3 4))         ; => a permutation of the input
```

`unify` substitutes symbols in terms to make them match. It returns the unified
term, or `"clash"` / `"cycle"` when unification fails:

```scheme
(unify '(f x (h)) '(f (h) y))      ; => (f (h) (h))
(unify '(f x y) '(g x y))          ; => "clash"
(unify '(f (g x) y) '(f y x))      ; => "cycle"
```

---

## Evaluating Data

`eval` evaluates a quoted expression or a string as code:

```scheme
(eval '(+ 1 2))                    ; => 3
(eval "(+ 1 2)")                   ; => 3
(eval `(list ,(+ 1 1) 3))          ; => (2 3)
```

Only evaluate code from trusted sources; `eval` executes it.

---

## Input and Output

Display text and write Lisp values:

```scheme
(display "Hello, world!")
(newline)
(writeline "Hello again")
(write '(1 2 3))
(newline)
```

Strings are displayed without quotes, while `write` can produce a representation
that is suitable for reading back.

Write through an in-memory output port:

```scheme
(let ((port (open-output-string)))
  (display "hello " port)
  (display "from Lisp" port)
  (get-output-string port))
```

Read from an in-memory input port:

```scheme
(let ((port (open-input-string "(+ 1 2)")))
  (read port))
```

Port procedures include `open-input-file`, `open-output-file`,
`call-with-input-file`, `call-with-output-file`, `read-line`, `read-char`,
`peek-char`, `read-string`, `flush-output-port`, and `close-*-port`.

Write a file:

```scheme
(call-with-output-file
  "example.txt"
  (lambda (port)
    (display "created by Lisp" port)
    (newline port)))
```

Read it back:

```scheme
(call-with-input-file
  "example.txt"
  (lambda (port)
    (read-line port)))
```

---

## Filesystem

```scheme
(file-exists? "examples.ss")
(directory-exists? "docs")
(current-directory)
(directory-list ".")
(directory-list-subdirs ".")
(file-size "README.md")
```

For example, copy and rename temporary files carefully:

```scheme
(if (file-exists? "example.txt")
    (begin
      (copy-file "example.txt" "example-copy.txt")
      (rename-file "example-copy.txt" "example-renamed.txt")
      (delete-file "example-renamed.txt"))
    #f)
```

---

## .NET Interop

Call static .NET methods with `call-static`:

```scheme
(call-static 'System.Math 'Sqrt 16.0)
(call-static 'System.Math 'Pow 2.0 10.0)
(call-static 'System.IO.Path 'GetFileName "/tmp/example.txt")
(call-static 'System.Math 'Abs -42.0)
```

Construct objects and call instance methods:

```scheme
(define text (new 'System.Text.StringBuilder))
(call text 'Append "Hello")
(call text 'Append " ")
(call text 'Append "world")
(call text 'ToString)
```

Properties and fields use `.`, with `.!` for mutation:

```scheme
(define now (call-static 'System.DateTime 'get_Now))
(. now 'Year)
```

Create .NET arrays and convert collections:

```scheme
(define arr (list->array '(1 2 3)))
(array->list arr)
```

There are also convenience forms for automatic conversion:

```scheme
(new+ 'System.Collections.Generic.List`1)
(call+ (new 'System.Text.StringBuilder) 'Append "hi")
(call-static+ 'System.Math 'Pow 2.0 10.0)
```

HTTP helpers can fetch text or JSON directly:

```scheme
(http-get "https://example.com/")
(http-get-json "https://api.example.com/status")
```

Post JSON data and receive parsed JSON in the result:

```scheme
(http-post-json
  "https://api.example.com/items"
  '((name . "Ada")))
```

Network calls are side-effecting and depend on connectivity, authentication,
and the remote service's response.

Load a NuGet package at runtime:

```scheme
(load-package "Newtonsoft.Json@13.0.3")
```

The return value is a list of loaded assembly names. See the interop guide for
assemblies, reflection rules, overloads, and package loading details.

---

## REPL and Developer Features

Useful REPL commands:

```text
:help
:env
:doc map
:expand (let ((x 2)) (* x x))
:load examples.ss
:time (expt 2 100000)
:disasm square
:bench 100
:history 20
:quit
```

Trace a procedure:

```scheme
(define (fib n)
  (if (< n 2)
      n
      (+ (fib (- n 1)) (fib (- n 2)))))

(trace #t)
(trace-clear)
(trace-add 'fib)
(trace-indent #t)
(fib 8)
(trace #f)
```

Profile a web expression with **Profile expression**, or inspect VM disassembly
with `:disasm`.

Set breakpoints at the REPL:

```text
:break fib
:break fib IF n=3
:continue
:step
:next
:finish
:backtrace
:locals
```

---

## Complete Small Programs

### Factorial

```scheme
(define (factorial n)
  (if (= n 0)
      1
      (* n (factorial (- n 1)))))

(factorial 10)          ; => 3628800
```

### Fibonacci

```scheme
(define (fib n)
  (let loop ((n n) (a 0) (b 1))
    (if (= n 0)
        a
        (loop (- n 1) b (+ a b)))))

(map fib '[0..10])
```

### Prime sieve

```scheme
(define (prime? n)
  (and (> n 1)
       (let loop ((d 2))
         (or (> (* d d) n)
             (and (not (= (remainder n d) 0))
                  (loop (+ d 1)))))))

(filter prime? (range-step 2 30 1))
```

### Greatest common divisor

```scheme
(define (gcd2 a b)
  (if (= b 0)
      (abs a)
      (gcd2 b (remainder a b))))

(gcd2 48 18)
```

### Quine

```scheme
((lambda (x)
   (list x (list 'quote x)))
 '(lambda (x)
    (list x (list 'quote x))))
```

### Counter object

```scheme
(define (make-counter start)
  (let ((n start))
    (lambda ()
      (let ((old n))
        (set! n (+ n 1))
        old))))

(define counter (make-counter 100))
(counter)
(counter)
(counter)
```

### Text analysis

```scheme
(define (describe-text s)
  (list
    (string-length s)
    (string-upcase s)
    (string-reverse s)
    (string-prefix? "hello" s)))

(describe-text "hello world")
```

### Word frequencies

```scheme
(define (count-items items)
  (let ((counts (make-hash-table)))
    (for-each
      (lambda (item)
        (hash-table-update!/default
          counts item
          (lambda (n) (+ n 1))
          0))
      items)
    counts))

(hash-table->alist
  (count-items '(red blue red green blue red)))
```

### Expression evaluator

This small interpreter evaluates arithmetic expressions containing symbols
looked up in an environment:

```scheme
(define (eval-simple expr env)
  (cond
    ((number? expr) expr)
    ((symbol? expr)
     (cdr (assoc expr env)))
    ((pair? expr)
     (case (car expr)
       ((+) (apply + (map (lambda (e) (eval-simple e env)) (cdr expr))))
       ((*) (apply * (map (lambda (e) (eval-simple e env)) (cdr expr))))
       ((-) (apply - (map (lambda (e) (eval-simple e env)) (cdr expr))))
       ((/) (apply / (map (lambda (e) (eval-simple e env)) (cdr expr))))
       (else (error "unknown operator" (car expr)))))
    (else (error "invalid expression" expr))))

(eval-simple '(* (+ x 2) y)
             '((x . 10) (y . 5)))
; => 60
```

Only a few operators are implemented, but the same pattern can evaluate
conditionals, variables, procedure calls, or a complete abstract syntax tree.

---

## Example Matrix and Coverage

| Area | Example entry point | Primary implementation | Regression section |
| --- | --- | --- | --- |
| Arithmetic and numeric tower | `(+ 1/3 1/6)`, `(expt 2 100)` | `source/Numeric.cs`, `lib/numbers.ss` | `Arithmetic`, `BigInteger / Numeric Tower`, `rational numbers`, `complex numbers` |
| Lists and dotted pairs | `(cdr '(a b . c))` | `source/CoreTypes.cs`, `lib/pairs.ss` | `Lists`, `dotted pairs`, `list? edge cases` |
| Function combinators | `(compose f g)`, `(negate pred)` | `lib/pairs.ss` | `identity/compose/negate` |
| Lazy streams | `(car (force (cdr (force naturals))))` | `lib/continuations.ss` | `Lazy and stateful`, `Delay and force` |
| Macros | `(define-syntax when ...)` | `source/Macro.cs`, `source/Expressions.cs`, `lib/macros.ss` | `Macros`, `define-syntax / syntax-rules`, `let-syntax / letrec-syntax` |
| Modules | `(import '(rename math-utils (square sqr)))` | `source/Expressions.cs`, `source/Prim.cs` | `Module system` |
| Continuations | `(call/cc (lambda (k) ...))` | `source/Continuations.cs`, `lib/continuations.ss` | `call/cc`, `call/cc-full`, `Nested call/cc`, `dynamic-wind` |
| Multiple values | `(receive (q r) expr body...)` | `lib/values.ss`, `lib/extras.ss` | `let-values / let*-values`, `receive` |
| Lazy sequences | `(unfold pred f g seed)` | `lib/extras.ss`, `lib/continuations.ss` | `extras / unfold`, `Delay and force`, `call/cc-full` |
| Hash tables | `(hash-table-update!/default ht 'k f 0)` | `lib/hashtables.ss`, `source/Prim.cs` | `hash tables`, `hash-table-update!/default` |
| Files and ports | `(directory-list ".")` | `lib/filesystem.ss`, `lib/ports.ss` | `file system`, `read from file`, `call-with-input-file` |
| .NET interop | `(call-static 'System.Math 'Sqrt 16.0)` | `source/Prim.cs`, reflection utilities | `.NET interop`, `Enhanced .NET interop` |
| REPL introspection | `:doc map`, `:disasm fib` | `source/InterpreterHost.cs`, `source/Prim.cs` | `introspection`, `debugger` |

## Source and Test Files

- Runtime implementation: `source/`
- Scheme standard library: `lib/`
- Example script: `examples.ss`
- Regression suite: `tests.ss`

## Navigation

- [Language guide](language.md)
- [Standard library guide](standard-library.md)
- [Interop guide](interop.md)
- [REPL guide](repl.md)
- [Full reference](reference.md)
- [Examples](examples.md)   