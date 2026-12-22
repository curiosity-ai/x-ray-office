namespace XRay.Office.Vector.Formulas;

/// <summary>What a token of the formula language is: <c>SmTokenType</c> (<c>starmath/inc/token.hxx</c>).</summary>
internal enum FormulaTokenType
{
    End, Special, None, Escape, Unknown, Blank, Sblank, Place, Nospace, Dotsdown,
    Newline, Dotsaxis, Dotslow, Dotsvert, Backepsilon, Dotsdiag, Dotsup, Error, Plus,
    Minus, Multiply, Divideby, Gt, Lt, Ge, Le, Assign, Neq, Gg, Ll, Parallel, Ortho,
    Equiv, Oper, Sum, Prod, Coprod, Im, Re, Hbar, Lambdabar, Plusminus, Minusplus, Sim,
    Simeq, Lim, Limsup, Liminf, Toward, Hadd, Naha, Over, Times, Cdot, Div, Slash,
    Backslash, Wideslash, Widebackslash, Frac, It, Matrix, Pound, Dpound, Stack, Binom,
    And, Or, Neg, Precedes, Succeeds, Notprecedes, Notsucceeds, Precedesequal,
    Succeedsequal, Precedesequiv, Succeedsequiv, Leftarrow, Rightarrow, Uparrow,
    Downarrow, Drarrow, Dlarrow, Dlrarrow, Def, Prop, Ndivides, Divides, Approx,
    Leslant, Geslant, Transl, Transr, Oplus, Ominus, Otimes, Odivide, Odot, Circ, Rsub,
    Rsup, Csub, Csup, Lsub, Lsup, From, To, Uoper, Boper, Setn, Setz, Setq, Setr, Setc,
    In, Notin, Ni, Emptyset, Subset, Subseteq, Supset, Supseteq, Nsubset, Nsupset,
    Nsubseteq, Nsupseteq, Intersect, Union, Setminus, Setquotient, Aleph, Wp, Infinity,
    Forall, Exists, Notexists, Font, Size, Color, Phantom, Italic, Nitalic, Bold,
    Nbold, Alignl, Alignc, Alignr, Underline, Overline, Overstrike, Bar, Fixed, Sans,
    Serif, Acute, Grave, Hat, Breve, Widevec, Widelvec, Wideharpoon, Widelharpoon,
    Widetilde, Widehat, Vec, Lvec, Harpoon, Lharpoon, Tilde, Circle, Check, Text,
    Number, Character, Ident, Left, Right, Underbrace, Overbrace, Lgroup, Rgroup,
    Lparent, Rparent, Lbracket, Rbracket, Ldbracket, Rdbracket, Lceil, Rceil, Lfloor,
    Rfloor, Langle, Rangle, Lbrace, Rbrace, Lline, Rline, Ldline, Rdline, Mline,
    Evaluate, Lrline, Lrdline, Nabla, Partial, Fourier, Laplace, Intd, Int, Iint,
    Iiint, Lint, Llint, Lllint, Dot, Ddot, Dddot, Func, Ln, Log, Exp, Sin, Cos, Tan,
    Cot, Sec, Csc, Sech, Csch, Sinh, Cosh, Tanh, Coth, Asin, Acos, Atan, Acot, Asinh,
    Acosh, Atanh, Acoth, Sqrt, Nroot, Fact, Abs, Rgb, Rgba, Hex, Htmlcol,
    Dvipsnamescol, Iconiccol, Mathmlcol,
}
