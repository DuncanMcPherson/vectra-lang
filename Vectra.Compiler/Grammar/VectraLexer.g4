lexer grammar VectraLexer;

INT         : 'int';
FLOAT       : 'float';
STRING      : 'string' ;
BOOL        : 'bool' ;
VOID        : 'void' ;

// ---- Declarations ----
CLASS       : 'class' ;
ENUM        : 'enum' ;
SPACE       : 'space' ;
ENTER       : 'enter' ;
INTERFACE   : 'interface' ;
STRUCT      : 'struct' ;
LET         : 'let' ;

// ---- Control flow ----
IF          : 'if' ;
ELSE        : 'else' ;
FOR         : 'for' ;
WHILE       : 'while' ;
RETURN      : 'return' ;
BREAK       : 'break' ;
CONTINUE    : 'continue' ;

// ---- OOP ----
NEW         : 'new' ;
THIS        : 'this' ;
STATIC      : 'static' ;
PUBLIC      : 'public' ;
PRIVATE     : 'private' ;
PROTECTED   : 'protected' ;
AS          : 'as' ;
IS          : 'is' ;
TYPEOF      : 'typeof';
SIZEOF      : 'sizeof';
WHERE       : 'where';
YIELD       : 'yield';
SWITCH      : 'switch';
CASE        : 'case';
TRY         : 'try';
CATCH       : 'catch';
FINALLY     : 'finally';
THROW       : 'throw';
DEFAULT     : 'default';
OVERRIDE    : 'override';
VIRTUAL     : 'virtual';
ABSTRACT    : 'abstract';
SEALED      : 'sealed';
READONLY    : 'readonly';
CONST       : 'const';
GET         : 'get';
SET         : 'set';

// ---- Async ----
ASYNC       : 'async' ;
AWAIT       : 'await' ;

// ---- Literal keywords ----
TRUE        : 'true' ;
FALSE       : 'false' ;
NULL        : 'null' ;

// ---- Punctuation ----
LEFT_PAREN    : '(' ;
RIGHT_PAREN   : ')' ;
LEFT_BRACE    : '{' ;
RIGHT_BRACE   : '}' ;
LEFT_BRACKET  : '[' ;
RIGHT_BRACKET : ']' ;
COMMA         : ',' ;
DOT           : '.' ;
SEMICOLON     : ';' ;
COLON         : ':' ;

// ---- Operators ----
PERCENT_EQUAL : '%=' ;
PERCENT       : '%' ;
STAR_EQUAL    : '*=' ;
STAR          : '*' ;
SLASH_EQUAL   : '/=' ;
SLASH         : '/' ;
PLUS_EQUAL    : '+=' ;
PLUS_PLUS     : '++' ;
PLUS          : '+' ;
MINUS_EQUAL   : '-=' ;
MINUS_MINUS   : '--' ;
MINUS         : '-' ;
BANG_EQUAL    : '!=' ;
BANG          : '!' ;
EQUAL_EQUAL   : '==' ;
EQUAL_GREATER : '=>' ;
EQUAL         : '=' ;
LESS_LESS_EQUAL : '<<=' ;
LESS_LESS : '<<' ;
LESS_EQUAL    : '<=' ;
LESS          : '<' ;
GREATER_GREATER_EQUAL : '>>=' ;
GREATER_GREATER : '>>' ;
GREATER_EQUAL : '>=' ;
GREATER       : '>' ;
QUESTION_QUESTION : '??' ;
QUESTION_DOT  : '?.' ;
AND           : '&&' ;
OR            : '||' ;

// ---- Literals ----
FLOAT_LITERAL
    : DECIMAL_DIGITS '.' DECIMAL_DIGITS EXPONENT? REAL_SUFFIX?
    | '.' DECIMAL_DIGITS EXPONENT? REAL_SUFFIX?
    | DECIMAL_DIGITS EXPONENT REAL_SUFFIX?
    | DECIMAL_DIGITS REAL_SUFFIX
    ;
INT_LITERAL
    : DECIMAL_INTEGER
    | HEX_INTEGER
    | BINARY_INTEGER
    ;
STRING_LITERAL : '"' ( ~["\\\r\n] | '\\' ~[\r\n] )* '"' ;

// ---- Identifiers (must come AFTER keywords) ----
IDENTIFIER : LETTER (LETTER | DIGIT)* ;

// ---- Skipped ----
WS            : [ \t\r\n]+ -> channel(HIDDEN) ;
LINE_COMMENT  : '//' ~[\r\n]* -> channel(HIDDEN) ;
BLOCK_COMMENT : '/*' .*? '*/' -> channel(HIDDEN) ;

// ---- Error handling (must be LAST) ----
UNTERMINATED_STRING : '"' ( ~["\\\r\n] | '\\' ~[\r\n] )* ;
ERROR_CHAR          : . ;

// ---- Fragments ----
fragment DIGIT  : [0-9] ;
fragment LETTER : [\p{L}_] ;
fragment DECIMAL_INTEGER : DECIMAL_DIGITS INTEGER_SUFFIX? ;
fragment HEX_INTEGER : '0' [xX] HEX_DIGITS INTEGER_SUFFIX? ;
fragment BINARY_INTEGER : '0' [bB] BINARY_DIGITS INTEGER_SUFFIX? ;

fragment DECIMAL_DIGITS : DIGIT ('_'* DIGIT)* ;
fragment HEX_DIGITS : HEX_DIGIT ('_'* HEX_DIGIT)* ;
fragment BINARY_DIGITS : BINARY_DIGIT ('_'* BINARY_DIGIT)* ;
fragment EXPONENT : [eE] [+-]? DECIMAL_DIGITS;
fragment REAL_SUFFIX : [fFdDmM] ;
fragment INTEGER_SUFFIX
    : [uU] [lL]?
    | [lL] [uU]?
    ;
fragment HEX_DIGIT : [0-9a-fA-F];
fragment BINARY_DIGIT : [01];