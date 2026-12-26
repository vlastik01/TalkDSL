#!/usr/bin/env python3
"""Reformat TalkDSL / Smalltalk .st sources so widget children are indented under their parents."""

from __future__ import annotations

import argparse
import sys
from dataclasses import dataclass, field
from pathlib import Path

INDENT = "    "
CHILD_SELECTORS = {
    "add:",
    "flyout:",
    "detail:",
    "content:",
    "itemTemplate:",
    "header:",
    "footer:",
    "titleView:",
    "pane:",
}


class FormatError(Exception):
    pass


@dataclass
class Tok:
    kind: str
    text: str


@dataclass
class Node:
    kind: str
    value: str = ""
    children: list["Node"] = field(default_factory=list)
    extra: str = ""


BINARY_CHARS = set("+-*/\\<>=~@%|&?,")


def tokenize(src: str) -> list[Tok]:
    tokens: list[Tok] = []
    i = 0
    n = len(src)
    while i < n:
        c = src[i]
        if c.isspace():
            i += 1
            continue
        if c == '"':
            j = src.find('"', i + 1)
            if j < 0:
                raise FormatError("Unterminated comment")
            tokens.append(Tok("comment", src[i : j + 1]))
            i = j + 1
            continue
        if c == "'":
            j = i + 1
            buf = ["'"]
            while True:
                if j >= n:
                    raise FormatError("Unterminated string")
                if src[j] == "'":
                    if j + 1 < n and src[j + 1] == "'":
                        buf.append("''")
                        j += 2
                        continue
                    buf.append("'")
                    j += 1
                    break
                buf.append(src[j])
                j += 1
            tokens.append(Tok("string", "".join(buf)))
            i = j
            continue
        if c == "$":
            if i + 1 >= n:
                raise FormatError("Dangling $")
            tokens.append(Tok("char", src[i : i + 2]))
            i += 2
            continue
        if c == "#":
            if i + 1 < n and src[i + 1] == "(":
                tokens.append(Tok("litarray", "#("))
                i += 2
                continue
            if i + 1 < n and src[i + 1] == "{":
                tokens.append(Tok("dict", "#{"))
                i += 2
                continue
            if i + 1 < n and src[i + 1] == "'":
                j = i + 2
                buf = ["#'"]
                while True:
                    if j >= n:
                        raise FormatError("Unterminated quoted symbol")
                    if src[j] == "'":
                        if j + 1 < n and src[j + 1] == "'":
                            buf.append("''")
                            j += 2
                            continue
                        buf.append("'")
                        j += 1
                        break
                    buf.append(src[j])
                    j += 1
                tokens.append(Tok("symbol", "".join(buf)))
                i = j
                continue
            j = i + 1
            if j < n and (src[j].isalpha() or src[j] == "_"):
                j += 1
                while j < n and (src[j].isalnum() or src[j] in "_:"):
                    j += 1
                tokens.append(Tok("symbol", src[i:j]))
                i = j
                continue
            if j < n and src[j] in BINARY_CHARS:
                j += 1
                while j < n and src[j] in BINARY_CHARS:
                    j += 1
                tokens.append(Tok("symbol", src[i:j]))
                i = j
                continue
            raise FormatError(f"Unsupported # literal at {i}")
        if c.isalpha() or c == "_":
            j = i + 1
            while j < n and (src[j].isalnum() or src[j] == "_"):
                j += 1
            if j < n and src[j] == ":" and (j + 1 >= n or src[j + 1] != "="):
                tokens.append(Tok("keyword", src[i : j + 1]))
                i = j + 1
            else:
                tokens.append(Tok("ident", src[i:j]))
                i = j
            continue
        if c.isdigit() or (c == "-" and i + 1 < n and src[i + 1].isdigit() and _allows_negative(tokens)):
            j = i + 1 if c == "-" else i
            if c != "-":
                j = i
            else:
                j = i + 1
            start = i
            while j < n and src[j].isdigit():
                j += 1
            if j + 1 < n and src[j] == "r" and src[j + 1].isalnum():
                j += 1
                while j < n and (src[j].isdigit() or ("A" <= src[j] <= "Z")):
                    j += 1
                tokens.append(Tok("number", src[start:j]))
                i = j
                continue
            if j + 1 < n and src[j] == "." and src[j + 1].isdigit():
                j += 1
                while j < n and src[j].isdigit():
                    j += 1
            if j < n and src[j] in "edED" and j + 1 < n and (
                src[j + 1].isdigit() or (src[j + 1] == "-" and j + 2 < n and src[j + 2].isdigit())
            ):
                j += 2
                while j < n and src[j].isdigit():
                    j += 1
            tokens.append(Tok("number", src[start:j]))
            i = j
            continue
        two = src[i : i + 2]
        if two == ":=":
            tokens.append(Tok("assign", ":="))
            i += 2
            continue
        if two == ">>":
            tokens.append(Tok("method", ">>"))
            i += 2
            continue
        simple = {
            "^": "caret",
            ".": "period",
            ";": "semi",
            "(": "lparen",
            ")": "rparen",
            "[": "lbracket",
            "]": "rbracket",
            "{": "lbrace",
            "}": "rbrace",
            ":": "colon",
            "!": "bang",
        }
        if c in simple:
            tokens.append(Tok(simple[c], c))
            i += 1
            continue
        if c in BINARY_CHARS or c == "|":
            if c == "|":
                tokens.append(Tok("binary", "|"))
                i += 1
                continue
            j = i + 1
            while j < n and src[j] in BINARY_CHARS and src[j] != "|":
                if src[j] == "-" and j + 1 < n and src[j + 1].isdigit():
                    break
                j += 1
            tokens.append(Tok("binary", src[i:j]))
            i = j
            continue
        raise FormatError(f"Unexpected character {c!r} at {i}")
    tokens.append(Tok("eof", ""))
    return tokens


def _allows_negative(tokens: list[Tok]) -> bool:
    if not tokens:
        return True
    return tokens[-1].kind in {
        "binary",
        "keyword",
        "lparen",
        "lbracket",
        "lbrace",
        "assign",
        "caret",
        "period",
        "litarray",
        "dict",
        "semi",
    }


def token_key(tokens: list[Tok]) -> list[tuple[str, str]]:
    return [(t.kind, t.text) for t in tokens if t.kind not in {"eof"}]


class Parser:
    def __init__(self, tokens: list[Tok]):
        self.tokens = tokens
        self.i = 0

    def peek(self, offset: int = 0) -> Tok:
        j = min(self.i + offset, len(self.tokens) - 1)
        return self.tokens[j]

    def next(self) -> Tok:
        tok = self.tokens[self.i]
        if tok.kind != "eof":
            self.i += 1
        return tok

    def accept(self, kind: str, text: str | None = None) -> Tok | None:
        tok = self.peek()
        if tok.kind == kind and (text is None or tok.text == text):
            return self.next()
        return None

    def expect(self, kind: str, text: str | None = None) -> Tok:
        tok = self.accept(kind, text)
        if tok is None:
            got = self.peek()
            raise FormatError(f"Expected {kind} {text or ''} got {got.kind} {got.text!r}")
        return tok

    def parse_file(self) -> Node:
        items: list[Node] = []
        while self.peek().kind != "eof":
            if self.peek().kind == "comment":
                items.append(Node("comment", self.next().text))
                continue
            if self.peek().kind == "string":
                items.append(Node("raw", self.next().text))
                continue
            if self.peek().kind == "bang":
                items.append(self.parse_chunk())
                continue
            if self.peek().kind == "ident" and self.peek().text == "Class" and self.peek(1).kind == "lbrace":
                self.next()
                items.append(Node("raw", "Class " + self.parse_tonel_class().value))
                continue
            if self.peek().kind == "lbrace" and self._looks_like_tonel_class():
                items.append(self.parse_tonel_class())
                continue
            if self.peek().kind == "lbrace":
                items.append(self.parse_tonel_method_pragma())
                continue
            if self._looks_like_class_decl():
                items.append(self.parse_class_decl())
                continue
            if self._looks_like_method():
                items.append(self.parse_method())
                continue
            if self.peek().kind in {"keyword", "ident", "binary", "caret"}:
                items.append(self.parse_pharo_chunk_method())
                continue
            raise FormatError(f"Unexpected token {self.peek().kind} {self.peek().text!r}")
        return Node("file", children=items)

    def _looks_like_tonel_class(self) -> bool:
        return self.peek().kind == "lbrace" and self.peek(1).kind == "symbol" and self.peek(1).text in {"#name", "name"}

    def _looks_like_class_decl(self) -> bool:
        # Superclass subclass: #Name
        if self.peek().kind != "ident":
            return False
        j = 1
        while self.peek(j).kind == "comment":
            j += 1
        return self.peek(j).kind == "keyword" and self.peek(j).text == "subclass:"

    def _looks_like_method(self) -> bool:
        if self.peek().kind != "ident":
            return False
        j = 1
        if self.peek(j).kind == "ident" and self.peek(j).text == "class":
            j += 1
        return self.peek(j).kind == "method"

    def parse_class_decl(self) -> Node:
        superclass = self.expect("ident").text
        self.expect("keyword", "subclass:")
        name = self.expect("symbol").text
        fields: list[tuple[str, str]] = []
        while self.peek().kind == "keyword":
            key = self.next().text
            val = self.next().text if self.peek().kind in {"string", "symbol", "ident"} else ""
            fields.append((key, val))
        period = self.accept("period")
        lines = [f"{superclass} subclass: {name}"]
        for key, val in fields:
            lines.append(INDENT + key + ((" " + val) if val else ""))
        if period:
            lines[-1] += "."
        return Node("class", "\n".join(lines))

    def parse_method(self) -> Node:
        class_name = self.expect("ident").text
        class_side = False
        if self.peek().kind == "ident" and self.peek().text == "class":
            self.next()
            class_side = True
        self.expect("method")
        header: list[str] = []
        while self.peek().kind not in {"lbracket", "eof"}:
            header.append(self.next().text)
        self.expect("lbracket")
        body = self.parse_body(stop="rbracket")
        self.expect("rbracket")
        return Node(
            "method",
            class_name,
            children=body,
            extra=("class" if class_side else "") + "|" + " ".join(header),
        )

    def parse_tonel_class(self) -> Node:
        chunks = [self.next().text]  # {
        depth = 1
        while depth and self.peek().kind != "eof":
            tok = self.next()
            chunks.append(tok.text)
            if tok.kind == "lbrace":
                depth += 1
            elif tok.kind == "rbrace":
                depth -= 1
        return Node("raw", " ".join(chunks))

    def parse_tonel_method_pragma(self) -> Node:
        chunks = [self.next().text]
        depth = 1
        while depth and self.peek().kind != "eof":
            tok = self.next()
            chunks.append(tok.text)
            if tok.kind == "lbrace":
                depth += 1
            elif tok.kind == "rbrace":
                depth -= 1
        return Node("raw", "{ " + " ".join(chunks[1:]))

    def parse_pharo_chunk_method(self) -> Node:
        parts: list[str] = []
        while self.peek().kind not in {"bang", "eof"}:
            parts.append(self.next().text)
        if self.peek().kind == "bang":
            self.next()
        body = " ".join(parts)
        return Node("raw", body + "!")

    def parse_chunk(self) -> Node:
        # Keep Pharo chunk syntax, but format method bodies between bangs when possible.
        parts = [self.next().text]
        body_tokens: list[Tok] = []
        while self.peek().kind not in {"bang", "eof"}:
            body_tokens.append(self.next())
        if self.peek().kind == "bang":
            self.next()
        # Chunk header vs method: if body tokens contain code, format as a body when it parses.
        text_head = " ".join(parts)
        if not body_tokens:
            return Node("raw", text_head + "!")
        saved = self.tokens
        saved_i = self.i
        try:
            inner = Parser(body_tokens + [Tok("eof", "")])
            body = inner.parse_body(stop="eof")
            if inner.peek().kind != "eof":
                raise FormatError("chunk leftover")
            node = Node("chunk", text_head, children=body)
        except FormatError:
            raw = text_head + "! " + " ".join(t.text for t in body_tokens) + " !"
            node = Node("raw", raw)
        self.tokens = saved
        self.i = saved_i
        return node

    def parse_body(self, stop: str) -> list[Node]:
        items: list[Node] = []
        while self.peek().kind not in {stop, "eof"}:
            if self.peek().kind == "comment":
                items.append(Node("comment", self.next().text))
                continue
            if self.peek().kind == "binary" and self.peek().text == "<":
                items.append(self.parse_pragma())
                continue
            if self.peek().kind == "binary" and self.peek().text == "|":
                items.append(self.parse_temps())
                continue
            if self.peek().kind == "period":
                self.next()
                continue
            stmt = self.parse_statement()
            items.append(stmt)
            self.accept("period")
        return items

    def parse_pragma(self) -> Node:
        self.expect("binary", "<")
        parts: list[str] = []
        while not (self.peek().kind == "binary" and self.peek().text == ">"):
            if self.peek().kind == "eof":
                raise FormatError("Unterminated pragma")
            parts.append(self.next().text)
        self.next()
        return Node("pragma", "<" + " ".join(parts) + ">")

    def parse_temps(self) -> Node:
        self.expect("binary", "|")
        names: list[str] = []
        while self.peek().kind == "ident":
            names.append(self.next().text)
        self.expect("binary", "|")
        return Node("temps", " ".join(names))

    def parse_statement(self) -> Node:
        if self.peek().kind == "caret":
            self.next()
            return Node("return", children=[self.parse_expr()])
        if self.peek().kind == "ident" and self.peek(1).kind == "assign":
            name = self.next().text
            self.next()
            return Node("assign", name, children=[self.parse_expr()])
        return self.parse_expr()

    def parse_expr(self) -> Node:
        expr = self.parse_cascade()
        return expr

    def parse_cascade(self) -> Node:
        recv = self.parse_keyword()
        if self.peek().kind != "semi":
            return recv
        messages = [self._as_message(recv)]
        receiver = recv.children[0] if recv.kind in {"send", "cascade"} else recv
        if recv.kind == "send":
            receiver = recv.children[0]
            messages = [Node("message", recv.value, children=recv.children[1:])]
        elif recv.kind == "cascade":
            receiver = recv.children[0]
            messages = recv.children[1:]
        else:
            # `foo; yourself` — first piece is a unary/binary/primary used as a message-less receiver.
            receiver = recv
            messages = []
        trailing = False
        pending_comments: list[Node] = []
        while self.accept("semi"):
            while self.peek().kind == "comment":
                pending_comments.append(Node("comment", self.next().text))
            if self.peek().kind == "semi":
                continue
            if self.peek().kind in {"period", "rparen", "rbracket", "rbrace", "eof"}:
                trailing = True
                break
            messages.extend(pending_comments)
            pending_comments = []
            messages.append(self.parse_cascade_message())
            trailing = self.peek().kind == "semi"
        messages.extend(pending_comments)
        node = Node("cascade", "trailing" if trailing else "", children=[receiver, *messages])
        return node

    def _as_message(self, expr: Node) -> Node:
        if expr.kind == "send":
            return Node("message", expr.value, children=expr.children[1:])
        raise FormatError("Cascade must start with a message send")

    def parse_cascade_message(self) -> Node:
        # unary / binary / keyword messages after ';'
        if self.peek().kind == "ident":
            return Node("message", self.next().text)
        if self.peek().kind == "binary":
            op = self.next().text
            arg = self.parse_unary()
            return Node("message", op, children=[arg])
        if self.peek().kind == "keyword":
            return self.parse_keyword_message()
        raise FormatError(f"Expected cascade message, got {self.peek().kind} {self.peek().text!r}")

    def parse_keyword(self) -> Node:
        recv = self.parse_binary()
        if self.peek().kind != "keyword":
            return recv
        msg = self.parse_keyword_message()
        return Node("send", msg.value, children=[recv, *msg.children])

    def parse_keyword_message(self) -> Node:
        parts: list[str] = []
        args: list[Node] = []
        while self.peek().kind == "keyword":
            parts.append(self.next().text)
            args.append(self.parse_binary())
        return Node("message", "".join(parts), children=args)

    def parse_binary(self) -> Node:
        left = self.parse_unary()
        while self.peek().kind == "binary" and self.peek().text != "|":
            op = self.next().text
            right = self.parse_unary()
            left = Node("send", op, children=[left, right])
        return left

    def parse_unary(self) -> Node:
        expr = self.parse_primary()
        while self.peek().kind == "ident" and self.peek().text not in {"class"}:
            # `class` after ident is handled at method header; inside expressions `Foo class` is unary.
            expr = Node("send", self.next().text, children=[expr])
        # Allow unary `class` too.
        while self.peek().kind == "ident":
            expr = Node("send", self.next().text, children=[expr])
        return expr

    def parse_primary(self) -> Node:
        tok = self.peek()
        if tok.kind in {"ident", "number", "string", "symbol", "char"}:
            self.next()
            return Node(tok.kind, tok.text)
        if tok.kind == "lparen":
            self.next()
            expr = self.parse_expr()
            self.expect("rparen")
            return Node("paren", children=[expr])
        if tok.kind == "lbracket":
            return self.parse_block()
        if tok.kind == "dict":
            return self.parse_dict()
        if tok.kind == "litarray":
            return self.parse_litarray()
        if tok.kind == "lbrace":
            return self.parse_brace()
        raise FormatError(f"Expected expression, got {tok.kind} {tok.text!r}")

    def parse_block(self) -> Node:
        self.expect("lbracket")
        params: list[str] = []
        while self.peek().kind == "colon":
            self.next()
            params.append(self.expect("ident").text)
        if params:
            self.expect("binary", "|")
        temps = None
        if self.peek().kind == "binary" and self.peek().text == "|":
            temps = self.parse_temps()
        stmts = self.parse_body(stop="rbracket")
        self.expect("rbracket")
        children = stmts if temps is None else [temps, *stmts]
        return Node("block", " ".join(params), children=children)

    def parse_dict(self) -> Node:
        self.expect("dict")
        items: list[Node] = []
        while self.peek().kind not in {"rbrace", "eof"}:
            if self.peek().kind == "comment":
                items.append(Node("comment", self.next().text))
                continue
            items.append(self.parse_expr())
            self.accept("period")
        self.expect("rbrace")
        return Node("dictionary", children=items)

    def parse_litarray(self) -> Node:
        self.expect("litarray")
        items: list[Node] = []
        while self.peek().kind not in {"rparen", "eof"}:
            if self.peek().kind == "comment":
                items.append(Node("comment", self.next().text))
                continue
            items.append(self.parse_literal_element())
        self.expect("rparen")
        return Node("litarray", children=items)

    def parse_literal_element(self) -> Node:
        tok = self.peek()
        if tok.kind in {"ident", "number", "string", "symbol", "char"}:
            self.next()
            if tok.kind == "ident" and tok.text in {"true", "false", "nil"}:
                return Node("ident", tok.text)
            if tok.kind == "ident":
                return Node("symbol", "#" + tok.text)
            return Node(tok.kind, tok.text)
        if tok.kind == "lparen":
            # Literal arrays may hold parenthesized expressions, e.g. #( (Cmd cancel: #timer) ).
            self.next()
            expr = self.parse_expr()
            self.expect("rparen")
            return Node("paren", children=[expr])
        if tok.kind == "litarray":
            return self.parse_litarray()
        if tok.kind == "dict":
            return self.parse_dict()
        if tok.kind == "binary" and self.peek().text == "-":
            self.next()
            num = self.expect("number")
            return Node("number", "-" + num.text)
        raise FormatError(f"Expected literal array element, got {tok.kind} {tok.text!r}")

    def parse_brace(self) -> Node:
        self.expect("lbrace")
        items: list[Node] = []
        while self.peek().kind not in {"rbrace", "eof"}:
            items.append(self.parse_expr())
            self.accept("period")
        self.expect("rbrace")
        return Node("brace", children=items)


class Printer:
    def print_file(self, node: Node) -> str:
        chunks: list[str] = []
        prev_kind = ""
        for item in node.children:
            text = self.print_top(item)
            if prev_kind in {"method", "class", "chunk"} and item.kind in {"method", "class", "comment", "chunk"}:
                chunks.append("")
            elif prev_kind == "comment" and item.kind in {"class", "method"}:
                chunks.append("")
            chunks.append(text)
            prev_kind = item.kind
        out = "\n".join(chunks).rstrip() + "\n"
        return out

    def print_top(self, node: Node) -> str:
        if node.kind == "comment":
            return node.value
        if node.kind == "class":
            return node.value
        if node.kind == "method":
            return self.print_method(node)
        if node.kind == "raw":
            return node.value
        if node.kind == "chunk":
            body = self.print_body(node.children, 1)
            return node.value + "!\n" + body + "!"
        raise FormatError(f"Unknown top node {node.kind}")

    def print_class(self, text: str) -> str:
        # Super subclass: #Name instanceVariableNames: '' classVariableNames: ''.
        parts = text.rstrip(".").split()
        if len(parts) >= 3 and parts[1] == "subclass:":
            lines = [f"{parts[0]} subclass: {parts[2]}"]
            rest = parts[3:]
            i = 0
            while i < len(rest):
                if i + 1 < len(rest):
                    lines.append(INDENT + rest[i] + " " + rest[i + 1])
                    i += 2
                else:
                    lines.append(INDENT + rest[i])
                    i += 1
            lines[-1] = lines[-1] + "."
            return "\n".join(lines)
        return text

    def print_method(self, node: Node) -> str:
        class_side, header = node.extra.split("|", 1)
        head = f"{node.value}{' class' if class_side == 'class' else ''} >> {header} ["
        body = self.print_body(node.children, 1)
        return head + "\n" + body + "]"

    def print_body(self, items: list[Node], indent: int) -> str:
        lines: list[str] = []
        pad = INDENT * indent
        statements = [it for it in items]
        # periods between statements, not after last
        printed_stmts: list[tuple[str, bool]] = []
        for item in statements:
            if item.kind == "comment":
                printed_stmts.append((pad + item.value, False))
            elif item.kind == "pragma":
                printed_stmts.append((pad + item.value, False))
            elif item.kind == "temps":
                printed_stmts.append((pad + "| " + item.value + " |", False))
            else:
                printed_stmts.append((self.print_stmt(item, indent), True))
        # add periods after statements except the last statement
        last_stmt = max((i for i, (_, is_stmt) in enumerate(printed_stmts) if is_stmt), default=-1)
        for i, (text, is_stmt) in enumerate(printed_stmts):
            if is_stmt and i != last_stmt:
                text = text + "."
            lines.append(text)
        return "".join(line + "\n" for line in lines)

    def print_stmt(self, node: Node, indent: int) -> str:
        pad = INDENT * indent
        if node.kind == "return":
            return pad + "^ " + self.print_expr(node.children[0], indent, "statement")
        if node.kind == "assign":
            return pad + node.value + " := " + self.print_expr(node.children[0], indent, "statement")
        return pad + self.print_expr(node, indent, "statement")

    def print_expr(self, node: Node, indent: int, context: str) -> str:
        text = self.print_raw(node, indent)
        if self.needs_parens(node, context):
            return self.wrap_parens(text, indent)
        return text

    def wrap_parens(self, text: str, indent: int) -> str:
        if "\n" not in text:
            return "(" + text + ")"
        lines = text.split("\n")
        lines[0] = "(" + lines[0]
        lines[-1] = lines[-1] + ")"
        return "\n".join(lines)

    def indent_block(self, text: str, indent: int) -> str:
        pad = INDENT * indent
        return "\n".join(pad + line if line else line for line in text.split("\n"))

    def needs_parens(self, node: Node, context: str) -> bool:
        if context == "statement":
            return False
        if node.kind in {"cascade", "assign"}:
            return True
        if node.kind == "send":
            sel = node.value
            if context == "receiver":
                return sel.endswith(":") or (sel[:1] in BINARY_CHARS)
            if context in {"binary", "keyword"}:
                return True
        if node.kind == "number" and node.value.startswith("-") and context == "receiver":
            return True
        return False

    def print_raw(self, node: Node, indent: int) -> str:
        if node.kind in {"ident", "number", "string", "symbol", "char"}:
            return node.value
        if node.kind == "paren":
            inner = node.children[0]
            printed = self.print_expr(inner, indent, "statement")
            return self.wrap_parens(printed, indent)
        if node.kind == "send":
            return self.print_send(node, indent)
        if node.kind == "cascade":
            return self.print_cascade(node, indent)
        if node.kind == "block":
            return self.print_block(node, indent)
        if node.kind == "dictionary":
            return self.print_dict(node, indent)
        if node.kind == "litarray":
            return self.print_litarray(node, indent)
        if node.kind == "brace":
            return self.print_brace(node, indent)
        raise FormatError(f"Unknown expr {node.kind}")

    def print_send(self, node: Node, indent: int) -> str:
        recv = self.print_expr(node.children[0], indent, "receiver")
        sel = node.value
        args = node.children[1:]
        if not args:
            return recv + " " + sel
        if not sel.endswith(":"):
            return recv + " " + sel + " " + self.print_expr(args[0], indent, "binary")
        parts = [p + ":" for p in sel.split(":") if p]
        bits = []
        for part, arg in zip(parts, args):
            bits.append(part + " " + self.print_expr(arg, indent, "keyword"))
        return recv + " " + " ".join(bits)

    def cascade_multiline(self, node: Node) -> bool:
        messages = [m for m in node.children[1:] if m.kind == "message"]
        if any(msg.value in CHILD_SELECTORS for msg in messages):
            return True
        if len(messages) > 1:
            return True
        if any(m.kind == "comment" for m in node.children[1:]):
            return True
        return any(self.is_multiline_arg(arg) for msg in messages for arg in msg.children)

    def is_multiline_arg(self, node: Node) -> bool:
        if node.kind in {"cascade", "dictionary", "block", "litarray"}:
            return True
        if node.kind == "paren":
            return self.is_multiline_arg(node.children[0])
        if node.kind == "send":
            return any(self.is_multiline_arg(c) for c in node.children)
        return False

    def print_cascade(self, node: Node, indent: int) -> str:
        receiver = node.children[0]
        messages = node.children[1:]
        real_messages = [m for m in messages if m.kind == "message"]
        trailing = node.value == "trailing"
        if not self.cascade_multiline(node):
            bits = [self.print_expr(receiver, indent, "receiver")]
            for msg in real_messages:
                bits.append(self.print_message(msg, indent))
            text = bits[0] + " " + "; ".join(bits[1:])
            if trailing:
                text += ";"
            return text
        lines = [self.print_expr(receiver, indent, "receiver")]
        seen = 0
        for msg in messages:
            if msg.kind == "comment":
                lines.append(INDENT * (indent + 1) + msg.value)
                continue
            seen += 1
            piece = self.print_message(msg, indent + 1)
            end = ";" if seen < len(real_messages) or trailing else ""
            lines.append(INDENT * (indent + 1) + piece + end)
        return "\n".join(lines)

    def print_message(self, node: Node, indent: int) -> str:
        sel = node.value
        args = node.children
        if not args:
            return sel
        if not sel.endswith(":"):
            return sel + " " + self.print_expr(args[0], indent, "binary")
        parts = [p + ":" for p in sel.split(":") if p]
        bits = []
        for part, arg in zip(parts, args):
            printed = self.print_expr(arg, indent, "keyword")
            bits.append(part + " " + printed)
        return " ".join(bits)

    def print_block(self, node: Node, indent: int) -> str:
        params = node.value.split() if node.value else []
        head = "["
        if params:
            head += " " + " ".join(":" + p for p in params) + " |"
        body_items = node.children
        # single short statement stays inline
        stmts = [c for c in body_items if c.kind not in {"comment", "temps", "pragma"}]
        if (
            not params
            and len(body_items) == 1
            and stmts
            and stmts[0].kind not in {"comment"}
        ):
            inner = self.print_stmt(stmts[0], 0).strip()
            if "\n" not in inner and len(inner) <= 72:
                return head + " " + inner + " ]"
        lines = [head]
        lines.append(self.print_body(body_items, indent + 1).rstrip("\n"))
        lines.append(INDENT * indent + "]")
        return "\n".join(lines)

    def print_dict(self, node: Node, indent: int) -> str:
        items = node.children
        if not items:
            return "#{ }"
        printed = []
        multiline = len([i for i in items if i.kind != "comment"]) > 1
        for item in items:
            if item.kind == "comment":
                printed.append(item.value)
                multiline = True
            else:
                text = self.print_expr(item, indent + 1, "statement")
                printed.append(text)
                if "\n" in text:
                    multiline = True
        if not multiline:
            return "#{ " + ". ".join(printed) + " }"
        lines = ["#{"]
        values = [p for p in printed]
        # periods between entries
        entries = []
        real = [i for i in items]
        stmt_indexes = [i for i, it in enumerate(real) if it.kind != "comment"]
        last = stmt_indexes[-1] if stmt_indexes else -1
        for i, item in enumerate(real):
            if item.kind == "comment":
                entries.append(INDENT * (indent + 1) + item.value)
            else:
                text = self.print_expr(item, indent + 1, "statement")
                suffix = "." if i != last else ""
                if "\n" in text:
                    first, *rest = text.split("\n")
                    entries.append(INDENT * (indent + 1) + first)
                    entries.extend(rest)
                    if suffix:
                        entries[-1] = entries[-1] + suffix
                else:
                    entries.append(INDENT * (indent + 1) + text + suffix)
        lines.extend(entries)
        lines.append(INDENT * indent + "}")
        return "\n".join(lines)

    def print_litarray(self, node: Node, indent: int) -> str:
        items = node.children
        printed = [
            self.print_expr(it, indent + 1, "statement")
            if it.kind in {"dictionary", "litarray", "paren", "send", "cascade", "block"}
            else self.print_literal(it)
            for it in items
        ]
        multiline = any("\n" in p for p in printed) or len(printed) > 4 or sum(len(p) for p in printed) > 72
        if not multiline:
            inner = " ".join(printed)
            return "#( " + inner + (" )" if printed else ")")
        lines = ["#("]
        for p in printed:
            if "\n" in p:
                first, *rest = p.split("\n")
                lines.append(INDENT * (indent + 1) + first)
                lines.extend(rest)
            else:
                lines.append(INDENT * (indent + 1) + p)
        lines.append(INDENT * indent + ")")
        return "\n".join(lines)

    def print_literal(self, node: Node) -> str:
        if node.kind in {"ident", "number", "string", "symbol", "char"}:
            return node.value
        return self.print_raw(node, 0)

    def print_brace(self, node: Node, indent: int) -> str:
        printed = [self.print_expr(it, indent, "statement") for it in node.children]
        if all("\n" not in p for p in printed) and sum(len(p) for p in printed) <= 72:
            return "{ " + ". ".join(printed) + " }"
        lines = ["{"]
        for i, p in enumerate(printed):
            suffix = "." if i < len(printed) - 1 else ""
            lines.append(INDENT * (indent + 1) + p + suffix)
        lines.append(INDENT * indent + "}")
        return "\n".join(lines)


def _tokens_equivalent(before: list[Tok], after: list[Tok]) -> None:
    skip = {"period", "lparen", "rparen"}
    b = [t for t in token_key(before) if t[0] not in skip]
    a = [t for t in token_key(after) if t[0] not in skip]
    # Empty cascade messages (`;;`) are dropped.
    def collapse(seq):
        out = []
        for item in seq:
            if item[0] == "semi" and out and out[-1][0] == "semi":
                continue
            out.append(item)
        return out
    b, a = collapse(b), collapse(a)
    if b != a:
        for i, (x, y) in enumerate(zip(b, a)):
            if x != y:
                raise FormatError(f"Token mismatch at {i}: {x} vs {y}")
        raise FormatError(f"Token count changed: {len(b)} -> {len(a)}")


def format_whole(src: str) -> str:
    tokens = tokenize(src)
    tree = Parser(tokens).parse_file()
    printed = Printer().print_file(tree)
    _tokens_equivalent(tokens, tokenize(printed))
    return printed


def format_source(src: str) -> str:
    try:
        return format_whole(src)
    except Exception:
        return format_best_effort(src)


def format_best_effort(src: str) -> str:
    """Format each method independently so one broken method does not block the file."""
    import re
    header = re.compile(r"(?m)^([A-Za-z_][A-Za-z0-9_]*)\s+(?:class\s+)?>>\s*([^\[\r\n]+?)\s*\[")
    out: list[str] = []
    pos = 0
    for match in header.finditer(src):
        out.append(src[pos:match.start()])
        open_idx = match.end() - 1
        close_idx = _matching_bracket(src, open_idx)
        if close_idx < 0:
            out.append(src[match.start():])
            return "".join(out)
        method_src = src[match.start():close_idx + 1]
        try:
            formatted = format_whole(method_src + "\n").rstrip() + "\n"
            out.append(formatted)
        except Exception:
            out.append(method_src)
            if not method_src.endswith("\n"):
                out.append("\n")
        pos = close_idx + 1
    out.append(src[pos:])
    return "".join(out)


def _matching_bracket(text: str, open_index: int) -> int:
    depth = 0
    in_string = False
    i = open_index
    while i < len(text):
        c = text[i]
        if c == "'":
            if in_string and i + 1 < len(text) and text[i + 1] == "'":
                i += 2
                continue
            in_string = not in_string
            i += 1
            continue
        if in_string:
            i += 1
            continue
        if c == '"':
            i += 1
            while i < len(text) and text[i] != '"':
                i += 1
            i += 1
            continue
        if c == "[":
            depth += 1
        elif c == "]":
            depth -= 1
            if depth == 0:
                return i
        i += 1
    return -1


def iter_st_files(roots: list[Path]) -> list[Path]:
    files: list[Path] = []
    for root in roots:
        for path in root.rglob("*.st"):
            parts = set(path.parts)
            if "bin" in parts or "obj" in parts or ".git" in parts:
                continue
            files.append(path)
    return sorted(files)


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("roots", nargs="+")
    parser.add_argument("--check", action="store_true")
    parser.add_argument("--write", action="store_true")
    args = parser.parse_args()
    files = iter_st_files([Path(r) for r in args.roots])
    failed = 0
    changed = 0
    for path in files:
        src = path.read_text(encoding="utf-8")
        if "methodsFor:" in src:
            print(f"SKIP {path}")
            continue
        try:
            formatted = format_source(src)
        except Exception as ex:
            failed += 1
            print(f"FAIL {path}: {ex}")
            continue
        if formatted != src:
            changed += 1
            if args.write:
                path.write_text(formatted, encoding="utf-8")
            elif args.check:
                print(f"WOULD CHANGE {path}")
        print(f"OK {path}")
    print(f"{len(files)} files, {changed} changed, {failed} failed")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
