parser grammar VectraParser;
options {tokenVocab=VectraLexer;}

program             : enterDecl* spaceDecl EOF ;

enterDecl           : ENTER qualifiedName SEMICOLON ;
spaceDecl           : SPACE qualifiedName SEMICOLON typeDecl* ;

qualifiedName       : IDENTIFIER (DOT IDENTIFIER)* ;

typeDecl            : classDecl ; // TODO: Add interfaces, enums (v2), and structs (v3)

classDecl           : modifier* CLASS IDENTIFIER LEFT_BRACE member* RIGHT_BRACE ;
member              : modifier* memberDecl;
memberDecl          : ctorDecl
                    | methodDecl
                    | fieldDecl
                    | propertyDecl
                    ;

methodDecl          : returnType IDENTIFIER LEFT_PAREN paramList? RIGHT_PAREN block ;
fieldDecl           : type IDENTIFIER (EQUAL expr)? SEMICOLON ;
propertyDecl        : type IDENTIFIER LEFT_BRACE accessor+ RIGHT_BRACE;
ctorDecl            : IDENTIFIER LEFT_PAREN paramList? RIGHT_PAREN block;

paramList           : param (COMMA param)* ;
param               : type IDENTIFIER ;

accessor            : modifier* (GET | SET) (block | SEMICOLON) ;
modifier            : STATIC | PUBLIC | PRIVATE | PROTECTED | VIRTUAL | ABSTRACT | SEALED | READONLY | OVERRIDE; // TODO: (v2) add async
type                : INT | FLOAT | STRING | BOOL | IDENTIFIER;
returnType          : type | VOID;

block               : LEFT_BRACE statement* RIGHT_BRACE ;

statement           : varDecl                                                               # VarDeclStmt
                    | block                                                                 # BlockStmt
                    | expr SEMICOLON                                                        # ExprStmt
                    | IF LEFT_PAREN expr RIGHT_PAREN statement (ELSE statement)?            # IfStmt
                    | WHILE LEFT_PAREN expr RIGHT_PAREN statement                           # WhileStmt
                    | FOR LEFT_PAREN forControl RIGHT_PAREN statement                       # ForStmt
                    | RETURN expr? SEMICOLON                                                # ReturnStmt
                    | BREAK SEMICOLON                                                       # BreakStmt
                    | CONTINUE SEMICOLON                                                    # ContinueStmt
                    ; // TODO: as, is, typeof, sizeof, yield, switch, try/catch/finally, throw

varDecl             : LET IDENTIFIER EQUAL expr SEMICOLON                                   # LetDecl
                    | type IDENTIFIER (EQUAL expr)? SEMICOLON                               # TypedDecl
                    ;

forControl          : initializer=forInit? SEMICOLON condition=expr? SEMICOLON step=expr? ;

forInit             : LET IDENTIFIER EQUAL expr                                                     # ForLetInit
                    | type IDENTIFIER EQUAL expr                                                    # ForTypedInit
                    | expr                                                                          # ForExprInit 
                    ;
                    
expr                : obj=expr DOT name=IDENTIFIER                                                  # GetExpr
                    | obj=expr QUESTION_DOT name=IDENTIFIER                                         # OptionalGetExpr
                    | callee=expr LEFT_PAREN argList? RIGHT_PAREN                                   # CallExpr
                    | target=expr op=(PLUS_PLUS | MINUS_MINUS)                                      # PostfixExpr
                    | op=(BANG | MINUS) right=expr                                                  # UnaryExpr
                    | operand=expr AS targetType=type                                               # CastExpr
                    | left=expr op=(STAR | SLASH | PERCENT) right=expr                              # FactorExpr
                    | left=expr op=(PLUS | MINUS) right=expr                                        # TermExpr
                    | left=expr op=(LESS | LESS_EQUAL | GREATER | GREATER_EQUAL) right=expr         # ComparisonExpr
                    | left=expr op=(EQUAL_EQUAL | BANG_EQUAL) right=expr                            # EqualityExpr
                    | left=expr op=AND right=expr                                                   # LogicalAndExpr
                    | left=expr op=OR right=expr                                                    # LogicalOrExpr
                    | <assoc=right> target=expr 
                                op=(EQUAL | PLUS_EQUAL | MINUS_EQUAL | STAR_EQUAL | SLASH_EQUAL | PERCENT_EQUAL) 
                                value=expr                                                          # AssignExpr
                    | NEW typeName=IDENTIFIER LEFT_PAREN argList? RIGHT_PAREN                       # NewExpr
                    | LEFT_PAREN inner=expr RIGHT_PAREN                                             # GroupingExpr
                    | name=IDENTIFIER                                                               # VariableExpr
                    | THIS                                                                          # ThisExpr
                    | literal=(INT_LITERAL | FLOAT_LITERAL | STRING_LITERAL | TRUE | FALSE | NULL)  # LiteralExpr
                    ;

argList             : expr (COMMA expr)* ;