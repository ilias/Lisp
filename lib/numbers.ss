
;; --- Arithmetic operators (variadic) ---
(infix! '+ 1)
(infix! '- 1)
(infix! '* 2)
(infix! '/ 2)

;; (+) ==> 0  ;  (+ 1 2 3) ==> 6
(define (+ . lst)       (reduce (lambda (a b)(CALLNATIVE 'AddObj a b)) 0 lst))
;; (-) negate a single number or subtract left-to-right.
;; (- 5) ==> -5  ;  (- 10 3 2) ==> 5
(define (- . lst)       (if (null? (cdr lst)) (CALLNATIVE 'NegObj (car lst)) (reduce (lambda (a b)(CALLNATIVE 'SubObj a b)) 0 lst)))
;; (/) ==> 1  ;  (/ 12 3 2) ==> 2
(define (/ . lst)       (reduce (lambda (a b)(CALLNATIVE 'DivObj a b)) 1 lst))
;; (*) ==> 1  ;  (* 2 3 4) ==> 24
(define (* . lst)       (reduce (lambda (a b)(CALLNATIVE 'MulObj a b)) 1 lst))

;; --- Comparison operators (variadic, chain-comparable) ---
;; (< 1 2 3) ==> #t  ;  (<= 1 1 2) ==> #t
(define (< . lst)       (COMPARE-ALL (lambda (a b) (LESSTHAN a b))       ,@lst))
;; (<= n ...) -- #t if each consecutive pair is in nondecreasing order.
(define (<= . lst)      (COMPARE-ALL (lambda (a b) (or (< a b) (= a b))) ,@lst))
;; (= n ...) -- #t if each consecutive pair compares equal.
(define (= . lst)       (COMPARE-ALL (lambda (a b) (try (eqv? (todouble a) (todouble b)) (eqv? a b))) ,@lst))
;; (<> n ...) -- #t if each consecutive pair compares unequal.
(define (<> . lst)      (COMPARE-ALL (lambda (a b) (not (= a b)))        ,@lst))
;; (>= n ...) -- #t if each consecutive pair is in nonincreasing order.
(define (>= . lst)      (COMPARE-ALL (lambda (a b) (not (< a b)))        ,@lst))
;; (> n ...) -- #t if each consecutive pair is in strictly descending order.
(define (>  . lst)      (COMPARE-ALL (lambda (a b) (not (<= a b)))       ,@lst))
(infix! '< 0)
(infix! '<= 0)
(infix! '= 0)
(infix! '<> 0)
(infix! '>= 0)
(infix! '> 0)

;; --- Numeric predicates and type tests ---

;; (abs a) -- absolute value.
(define (abs a)         (if (< a 0) (neg a) a))

;; Trigonometric functions (input in radians).
(define (acos a)        (call-static 'System.Math 'Acos (todouble a)))
;; (asin a) -- inverse sine of a, returned in radians as a double.
(define (asin a)        (call-static 'System.Math 'Asin (todouble a)))
;; (atan a) -- inverse tangent of a, returned in radians as a double.
(define (atan a)        (call-static 'System.Math 'Atan (todouble a)))

;; Bitwise integer operations.
;; (bit-and a b) -- bitwise AND of two integers.
;; (bit-or a b)  -- bitwise OR.
;; (bit-xor a b) -- bitwise XOR.
;; Example: (bit-and 12 10) ==> 8  (1100 AND 1010 = 1000)
(define (bit-and a b)   (CALLNATIVE 'BitAndObj a b))
;; (bit-or a b) -- bitwise OR of two integers.
(define (bit-or a b)    (CALLNATIVE 'BitOrObj a b))
;; (bit-xor a b) -- bitwise exclusive OR of two integers.
(define (bit-xor a b)   (CALLNATIVE 'BitXorObj a b))
(infix! 'bit-and 0)
(infix! 'bit-or 0)
(infix! 'bit-xor 0)

;; (ceiling x) -- smallest integer >= x; exact integers are returned unchanged.
(define (ceiling x)     (if (exact? x) x (call-static 'System.Math 'Ceiling (todouble x))))
;; Trigonometric: cos, sin, tan, acos, asin, atan (radians).
(define (cos a)         (call-static 'System.Math 'Cos (todouble a)))

;; E -- Euler's number (2.718...).
(define E               (get 'System.Math 'E))
;; e -- lowercase alias for Euler's number.
(define e               E)

;; (even? x) -- #t if x is divisible by 2.
(define (even? x)       (= (remainder x 2) 0))

;; (exact? x) -- #t if x is an exact integer or rational.
(define (exact? x)      (let ((t (call x 'GetType)))
                          (or (eqv? t (get-type "System.Int32"))
                              (eqv? t (get-type "System.Numerics.BigInteger"))
                              (eqv? t (get-type "Lisp.Rational")))))
;; (exp a) -- e raised to a, returned as a double.
(define (exp a)         (call-static 'System.Math 'Exp (todouble a)))

;; (expt a b) -- a raised to the power b.  Also aliased as (** a b).
;; Example: (expt 2 10) ==> 1024
(define (expt a b)      (CALLNATIVE 'PowObj a b))
;; (** a b) -- raise a to the power b; equivalent to expt.
(define (** a b)        (expt a b))
(define (^ a b)         (expt a b))
(infix! '** 3)
(infix! '^ 3)

;; (! n) -- factorial of n.
;; Example: (! 5) ==> 120
(define (! a)           (if (<= a 1) 1 (* a (! (- a 1)))))

;; (!f n) -- factorial approximation using Stirling's formula.
;; Example: (!f 5) ==> 118.019 (approximation of 5!)
(define (!f n) (* (sqrt (* 2 pi n)) (** (/ n e) n)))
;; using Stirling's approximation for factorial and infix notation.
(define (!ff n) { (sqrt {2 * pi * n}) * ((n / e) ^ n) })

;; (fib n) -- nth Fibonacci number (iterative, O(n) time).
;; Example: (fib 10) ==> 55
;; (define (fib n)         (if (<= n 2) 1 (+ (fib (- n 1)) (fib (- n 2)))))
(define (fib n)         (define (loop a b k)
                          (if (= k 0)
                              a
                              (loop b (+ a b) (- k 1))))
                        (loop 0 1 n))
;; define fibonacci function using the  Binet's Formula
(define (fib-bin n)    (round (/ (- (** phi n) (** psi n)) (sqrt 5))))

;; (floor a) -- largest integer <= a; exact integers are returned unchanged.
(define (floor a)       (if (exact? a) a (call-static 'System.Math 'Floor (todouble a))))

;; (gcd a...) -- greatest common divisor of all arguments.
;; Example: (gcd 12 8 6) ==> 2
(define (%gcd2 a b)     (if (= b 0) (abs a) (%gcd2 b (remainder a b))))
;; (gcd n ...) -- greatest common divisor of the arguments; returns 0 with no arguments.
(define (gcd . args)    (if (null? args) 0 (foldl %gcd2 (abs (car args)) (cdr args))))

;; (lcm a...) -- least common multiple of all arguments.
;; Example: (lcm 4 6) ==> 12
(define (lcm . args)
  (if (null? args) 1
      (foldl (lambda (acc x)
               (let ((g (%gcd2 acc x)))
                 (if (= g 0) 0 (quotient (* (abs acc) (abs x)) g))))
             (abs (car args)) (cdr args))))

;; (inexact? x) -- #t if x is not exact (i.e., a floating-point number).
(define (inexact? x)    (not (exact? x)))

;; (integer? n) -- #t if n is an integer (exact or inexact whole number).
(define (integer? n)
  (and (number? n)
       (or (exact? n)
           (try (= (todouble n) (todouble (tointeger n))) #f))))
;; (int? n) -- alias for integer?.
(define (int? n)        (integer? n))

;; (log a) -- natural logarithm of a, returned as a double.
(define (log a)         (call-static 'System.Math 'Log (todouble a)))
;; (log10 a) -- base-10 logarithm of a.
(define (log10 a)       (call-static 'System.Math 'Log10 (todouble a)))

;; (max x ...) -- return the largest of the given numbers.
(define (max x . lst)
  (if (null? lst) 
      x
      (let ((n (max ,@lst)))
        (if (< x n) n x))))

;; (min x ...) -- return the smallest of the given numbers.
(define (min x . lst)
  (if (null? lst) 
      x
      (let ((n (min ,@lst)))
        (if (< x n) x n))))

;; (modulo x y) -- modulo with the sign of the divisor (y).
;; Differs from remainder when the signs differ.
;; Example: (modulo -7 3) ==> 2   ;  (remainder -7 3) ==> -1
(define (modulo x y)
  (let ((r (remainder x y)))
    (if (or (zero? r)
            (and (positive? r) (positive? y))
            (and (negative? r) (negative? y)))
        r
        (+ r y))))
(infix! 'modulo  0)

;; (neg a) -- negate a (multiply by -1).
(define (neg a)         (CALLNATIVE 'NegObj a))
;; (negative? a) -- #t if a < 0.
(define (negative? a)   (< a 0))

;; (number? n) -- #t if n is any supported numeric type.
(define (number? n)     (let ((t (call n 'GetType)))
                          (or (eqv? t (get-type "System.Int32"))
                              (eqv? t (get-type "System.Double"))
                              (eqv? t (get-type "System.Numerics.BigInteger"))
                              (eqv? t (get-type "Lisp.Rational"))
                              (eqv? t (get-type "System.Numerics.Complex")))))
;; (odd? x) -- #t if integer x is not divisible by two.
(define (odd? x)        (if (even? x) #f #t))

;; PI -- the mathematical constant π (3.14159...).
(define PI              (get 'System.Math 'PI))
;; pi -- lowercase alias for π.
(define pi              PI)
;; (positive? x) -- #t if x > 0.
(define (positive? x)   (> x 0))
;; (pow x y) -- alias for (expt x y) using System.Math.Pow (always returns double).
(define (pow x y)       (call-static 'System.Math 'Pow (todouble x) (todouble y)))

;; (quotient x y) -- integer division truncating toward zero.
;; Example: (quotient 13 4) ==> 3
(define (quotient x y)  (CALLNATIVE 'IDivObj x y))
(infix! 'quotient 0)
;; (real? n) -- #t for real-valued numbers, including complex values with zero imaginary part.
(define (real? n)       (and (number? n)
                             (or (not (eqv? (call n 'GetType) (get-type "System.Numerics.Complex")))
                                 (= (call n 'Imaginary) 0.0))))
;; (reciprocal n) -- 1/n ; returns "oops!" if n is zero.
(define (reciprocal n)  (if (= n 0) "oops!" (/ 1 n)))

;; (remainder x y) -- remainder with the sign of the dividend (x).
;; Example: (remainder 13 4) ==> 1  ;  (remainder -13 4) ==> -1
(define (remainder x y) (CALLNATIVE 'ModObj x y))
(infix! 'remainder 0)
(define (round a)       (if (exact? a) a (call-static 'System.Math 'Round (todouble a))))
;; (sin a) -- sine of a in radians, returned as a double.
(define (sin a)         (call-static 'System.Math 'Sin (todouble a)))
;; (sort lst [less?]) -- return a sorted copy of lst.
;; The optional less? predicate defaults to <=.
;; Example: (sort '(3 1 4 1 5 9 2 6)) ==> (1 1 2 3 4 5 6 9)
;; Example: (sort '(3 1 4) >=) ==> (4 3 1)
(define (sort l . opts)
  (let ((less? (if (null? opts) (lambda (a b) (<= a b)) (car opts))))
    (define (sort* l)
      (define (insert x l)
        (if (null? l)
            (list x)
            (if (less? x (car l))
                (cons x l)
                (cons (car l) (insert x (cdr l))))))
      (if (null? l)
          '()
          (insert (car l) (sort* (cdr l)))))
    (sort* l)))

;; (sort-by f lst) -- sort lst by the key function f (ascending).
;; Example: (sort-by string-length '("banana" "fig" "apple")) ==> ("fig" "apple" "banana")
(define (sort-by f l)
  (define (insert x l)
    (if (null? l)
        (list x)
        (if (<= (f x) (f (car l)))
            (cons x l)
            (cons (car l) (insert x (cdr l))))))
  (if (null? l)
      '()
      (insert (car l) (sort-by f (cdr l)))))

;; (sqrt a) -- square root of a as a double, using System.Math.Sqrt.
(define (sqrt a)        (call-static 'System.Math 'Sqrt (todouble a)))
;; PHI -- the golden ratio φ = (1 + √5) / 2 ≈ 1.61803...
(define PHI             (/ (+ 1 (sqrt 5)) 2))
;; Common mathematical constants; uppercase names match the existing PI/E/PHI convention.
(define TAU             (get 'System.Math 'Tau))
(define tau             TAU)
(define SQRT2           (sqrt 2))
(define sqrt2           SQRT2)
(define SQRT3           (sqrt 3))
(define sqrt3           SQRT3)
(define LN2             (log 2))
(define ln2             LN2)
(define LN10            (log 10))
(define ln10            LN10)
(define phi             PHI)
(define PSI             (/ 1 PHI))
(define psi             PSI)
;; (tan a) -- tangent of a in radians, returned as a double.
(define (tan a)         (call-static 'System.Math 'Tan (todouble a)))
;; (todouble a) -- coerce a to a System.Double (inexact real).
(define (todouble a)      (call-static 'System.Convert 'ToDouble a))
;; (tointeger a) -- coerce a to a System.Int32 (truncates decimals).
(define (tointeger a)     (call-static 'System.Convert 'ToInt32 a))
(define (truncate x)      (if (exact? x) x (exact->inexact (tointeger (call-static 'System.Math 'Truncate x)))))
;; (zero? x) -- #t if x is zero.
(define (zero? x)         (= x 0))
;; (square x) -- return x * x.
(define (square x)        (* x x))
;; Every supported number is complex; rational? excludes complex values and non-finite doubles.
(define (complex? n)      (number? n))
(define (rational? n)
  (let ((t (call n 'GetType)))
    (or (eqv? t (get-type "System.Int32"))
        (eqv? t (get-type "System.Numerics.BigInteger"))
        (eqv? t (get-type "Lisp.Rational"))
        (and (eqv? t (get-type "System.Double")) (finite? n)))))

;; (exact->inexact n) -- convert exact integer to inexact double.
;; (inexact->exact n) -- convert an inexact double to its exact rational value.
;; Example: (exact->inexact 3) ==> 3.0
;; Example: (inexact->exact 3.5) ==> 7/2
(define (exact->inexact n) (todouble n))
; inexact->exact: use the C# DoubleToExact for inexact inputs to get an exact Rational
(define (inexact->exact n) (if (exact? n) n (CALLNATIVE 'DoubleToExact (todouble n))))
;; exact / inexact -- R7RS short names for the same conversions.
(define exact   inexact->exact)
(define inexact exact->inexact)

;; Radix conversions use lowercase digits 0-9 and a-z.
(define (%valid-radix? radix)
  (and (exact? radix) (integer? radix) (<= 2 radix 36)))

;; (number->string n [radix]) -- convert number n to its string representation.
;; Optional exact integer radix from 2 through 36 selects the base. Default is base 10.
;; Example: (number->string 255 16) ==> "ff"
;; Example: (number->string -255 16) ==> "-ff"
(define (number->string n . rest)
  (if (null? rest)
      (if (number? n)
          (call-static 'Lisp.Util 'NumberToString n)
          (call n 'ToString))
      (let ((radix (car rest)))
        (if (not (%valid-radix? radix))
            (error "number->string: radix must be an exact integer from 2 through 36" radix)
            (cond
              ((= radix 10) (number->string n))
              ((negative? n) (string-append "-" (number->string (neg n) radix)))
              ((zero? n) "0")
              (else
               (let loop ((k n) (digits '()))
                 (if (zero? k)
                     (list->string
                       (map (lambda (d)
                              (integer->char (if (< d 10) (+ d 48) (+ d 87))))
                            digits))
                     (loop (quotient k radix)
                           (cons (remainder k radix) digits))))))))))

;; (base b n) -- return the string representation of integer n in base b.
;; Example: (base 2 123) ==> "1111011"
;; Example: (base 16 255) ==> "ff"
(define (base b n) (number->string n b))
(infix! 'base 0)

;; Convert a real value to normalized scientific notation, keeping exact
;; integer digits and using shortest round-trip digits for inexact values.
(define (%scientific-real-string n)
  (let* ((source (if (eqv? (call n 'GetType) (get-type "Lisp.Rational"))
                     (todouble n)
                     n))
         (raw (number->string source))
         (len (string-length raw))
         (negative (and (> len 0) (char=? (string-ref raw 0) #\-)))
         (unsigned (if negative (substring raw 1 len) raw)))
    (if (or (string=? raw "+nan.0")
            (string=? raw "+inf.0")
            (string=? raw "-inf.0"))
        raw
        (let* ((exp-pos (let loop ((i 0))
                          (if (= i (string-length unsigned))
                              #f
                              (if (or (char=? (string-ref unsigned i) #\e)
                                      (char=? (string-ref unsigned i) #\E))
                                  i
                                  (loop (+ i 1))))))
               (mantissa (if exp-pos (substring unsigned 0 exp-pos) unsigned))
               (exp-text (if exp-pos (substring unsigned (+ exp-pos 1) (string-length unsigned)) "0"))
               (exp-negative (and (> (string-length exp-text) 0)
                                  (char=? (string-ref exp-text 0) #\-)))
               (exp-start (if (and (> (string-length exp-text) 0)
                                   (or exp-negative (char=? (string-ref exp-text 0) #\+)))
                              1
                              0))
               (explicit-exponent (if (= exp-start (string-length exp-text))
                                      0
                                      (* (if exp-negative -1 1)
                                         (string->number (substring exp-text exp-start (string-length exp-text))))))
               (dot-pos (let loop ((i 0))
                          (if (= i (string-length mantissa))
                              #f
                              (if (char=? (string-ref mantissa i) #\.)
                                  i
                                  (loop (+ i 1))))))
               (decimal-pos (if dot-pos dot-pos (string-length mantissa)))
               (digits (list->string
                         (reverse
                           (let loop ((i 0) (acc '()))
                             (if (= i (string-length mantissa))
                                 acc
                                 (let ((c (string-ref mantissa i)))
                                   (loop (+ i 1) (if (char=? c #\.) acc (cons c acc)))))))))
               (first-nonzero (let loop ((i 0))
                                (if (= i (string-length digits))
                                    i
                                    (if (char=? (string-ref digits i) #\0)
                                        (loop (+ i 1))
                                        i)))))
          (if (= first-nonzero (string-length digits))
              (string-append (if negative "-" "") "0e0")
              (let* ((end (let loop ((i (string-length digits)))
                            (if (and (> i (+ first-nonzero 1))
                                     (char=? (string-ref digits (- i 1)) #\0))
                                (loop (- i 1))
                                i)))
                     (significand (substring digits first-nonzero end))
                     (exponent (+ explicit-exponent decimal-pos (- first-nonzero) -1)))
                (string-append
                  (if negative "-" "")
                  (substring significand 0 1)
                  (if (> (string-length significand) 1)
                      (string-append "." (substring significand 1 (string-length significand)))
                      "")
                  "e"
                  (number->string exponent))))))))

;; (number->scientific-string n) -- return normalized base-10 scientific notation.
;; Rationals and complex components are converted to inexact real values.
(define (number->scientific-string n)
  (if (not (number? n))
      (error "number->scientific-string: expected a number" n)
      (if (and (eqv? (call n 'GetType) (get-type "System.Numerics.Complex"))
               (not (= (imag-part n) 0.0)))
          (let ((real (real-part n))
                (imag (imag-part n)))
            (if (= real 0.0)
                (string-append
                  (if (< imag 0.0) "-" "")
                  (%scientific-real-string (abs imag))
                  "i")
                (string-append
                  (%scientific-real-string real)
                  (if (< imag 0.0) "-" "+")
                  (%scientific-real-string (abs imag))
                  "i")))
          (%scientific-real-string n))))

;; Internal helper: value of character c as a digit in radix, or #f if invalid.
;; Uses char->integer (ordinal) comparisons to avoid culture-sensitive char<? ordering.
(define (%digit-val c radix)
  (let* ((i (char->integer c))
         (d (cond ((and (<= 48 i) (<= i  57)) (- i 48))          ; '0'-'9'
                  ((and (<= 97 i) (<= i 122)) (+ 10 (- i 97)))   ; 'a'-'z'
                  ((and (<= 65 i) (<= i  90)) (+ 10 (- i 65)))   ; 'A'-'Z'
                  (else radix))))
    (if (< d radix) d #f)))

;; Internal helper: parse a non-empty unsigned integer string in the given radix.
(define (%parse-unsigned s radix)
  (let ((len (string-length s)))
    (if (= len 0)
        #f
        (let loop ((i 0) (n 0))
          (if (= i len)
              n
              (let ((d (%digit-val (string-ref s i) radix)))
                (if d (loop (+ i 1) (+ (* n radix) d)) #f)))))))

;; (string->number s [radix]) -- parse a numeric string s and return the number,
;; or #f if the string is not a valid number.
;; Handles "+nan.0", "+inf.0", "-inf.0", integers, floats, and radix prefixes.
;; Example: (string->number "3.14")     ==> 3.14
;; Example: (string->number "ff" 16)    ==> 255
;; Example: (string->number "-ff" 16)   ==> -255
;; Example: (string->number "abc")      ==> #f
(define (string->number s . rest)
  (try (if (null? rest)
           (cond ((equal? s "+nan.0")  (/ 0.0 0.0))
                 ((equal? s "+inf.0")  (/ 1.0 0.0))
                 ((equal? s "-inf.0")  (/ -1.0 0.0))
                 ((or (string-contains s ".")
                      (string-contains s "E")
                      (string-contains s "e"))
                  (string->real s))
                 (else (string->integer s)))
           (let* ((radix (car rest))
                  (len   (string-length s)))
             (cond
               ((not (%valid-radix? radix)) #f)
               ((= len 0) #f)
               ((char=? (string-ref s 0) #\-)
                (let ((n (%parse-unsigned (substring s 1 len) radix)))
                  (and n (neg n))))
               ((char=? (string-ref s 0) #\+)
                (%parse-unsigned (substring s 1 len) radix))
               (else (%parse-unsigned s radix)))))
       #f))

;; --- Numeric predicates (R7RS) ---

;; (exact-integer? x) -- #t if x is both exact and an integer.
(define (exact-integer? x)    (and (integer? x) (exact? x)))
;; (infinite? x) -- #t if x is positive or negative infinity.
(define (infinite? x)         (call-static 'System.Double 'IsInfinity (todouble x)))
;; (nan? x) -- #t if x is IEEE NaN (not-a-number).
(define (nan? x)              (call-static 'System.Double 'IsNaN (todouble x)))
;; (finite? x) -- #t if x is a finite number (not infinite and not NaN).
(define (finite? x)           (not (or (infinite? x) (nan? x))))
;; (atan2 y x) -- two-argument arc-tangent; returns angle in radians.
(define (atan2 y x)           (call-static 'System.Math 'Atan2 (todouble y) (todouble x)))
;; (floor-quotient x y) -- greatest integer q such that q*y <= x (floor toward -inf).
;; (floor-remainder x y) -- x - y * (floor-quotient x y).
;; Works correctly for negative operands and for exact BigInteger arguments.
;; Example: (floor-quotient  10  3) ==>  3
;; Example: (floor-quotient -10  3) ==> -4
;; Example: (floor-remainder 10  3) ==>  1
;; Example: (floor-remainder -10 3) ==>  2
(define (floor-quotient x y)
  (let ((q (quotient  x y))
        (r (remainder x y)))
    (if (or (zero? r)
            (and (positive? r) (positive? y))
            (and (negative? r) (negative? y)))
        q
        (- q 1))))
;; (floor-remainder x y) -- remainder corresponding to floor-quotient.
(define (floor-remainder x y) (- x (* y (floor-quotient x y))))
;; floor-quotient / floor-remainder: division rounding toward negative infinity.
;; truncate-quotient / truncate-remainder: aliases for quotient/remainder (toward zero).
(define (truncate-quotient x y)  (quotient  x y))
;; (truncate-remainder x y) -- remainder corresponding to division truncated toward zero.
(define (truncate-remainder x y) (remainder x y))
;; (bit-not x) -- bitwise complement: ~x  (equals -(x+1) for signed integers).
;; Example: (bit-not 0) ==> -1
(define (bit-not x)           (- -1 x))
;; (arithmetic-shift x n) -- shift x left by n bits (right shift for n < 0).
;; Uses floor division for right shifts so that negative numbers shift correctly.
;; Example: (arithmetic-shift  1  4) ==>  16
;; Example: (arithmetic-shift 16 -2) ==>   4
;; Example: (arithmetic-shift -1 -1) ==>  -1  (sign-extending right shift)
(define (arithmetic-shift x n)
  (if (>= n 0)
      (* x (expt 2 n))
      (floor-quotient x (expt 2 (neg n)))))
