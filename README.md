# Vectra
Vectra is a statically typed, class-based programming language. Its compiler, vecc, is written in C# and uses ANTLR for lexing and parsing. The v1 goal is for Vectra to compile itself.

**Status:** early development, working toward v0.1.0. Programs are single `.vec` files run by a built-in interpreter.

## A taste of Vectra

```
space Demo;

class Counter {
    int count = 0;
    readonly int step;
    
    Counter(int step) {
        this.step = step;
    }
    
    int Next() {
        count += step;
        return count;
    }
}

class Program {
    static void Main() {
        let counter = new Counter(2);
        for (let i = 0; i < 3; i++) {
            Console.PrintLine(counter.Next() as string);
        }
        float half = 1 as float / 2.0;
        Console.PrintLine(half as string);
    }
}
```

## Language Basics

- Every file declares a `space` (Vectra's namespace), and every type lives in one. `enter` imports another space.
- Execution starts at `Program.Main`, which returns `void` or `int`.
- Types are `int` (32-bit), `float` (double precision), `string`, `bool`, and classes.
- `let` infers a variable's type.
- `as` converts between types, for example `i as float` or `count as string`.
- Built-ins live in `Vectra.Core`, which every file enters automatically: `Console.Print`, `Console.PrintLine`, and `Console.ReadLine`.

## Install

Download the archive for your platform (`linux-x64`, `win-x64`, or `osx-x64`) from the [Releases Page](https://github.com/DuncanMcPherson/vectra-lang/releases), extract it and put `vecc` on your `PATH`. The binaries are self-contained, so .NET does not need to be installed.

The binaries are not signed with a developer certificate. If macOS blocks `vecc` run `xattr -d com.apple.quarantine vecc`.

## Usage

```sh
vecc run program.vec        # run a program
vecc run program.vec --ast  # print the syntax tree instead of running
```

## Building from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download) and Java, which ANTLR uses to generate the lexer and parser during the build.

```sh
dotnet build Vectra.slnx
dotnet run --project Vectra -- run samples/hello.vec
```

`samples/errors.vec` contains deliberate mistakes, to show the diagnostics.

## Project layout
| Path | Contents |
| ---- | -------- |
| `Vectra/` | The `vecc command-line app |
| `Vectra.Compiler/` | Grammar, AST, semantic analysis and interpreter |
| `samples/` | Example programs |
| `scripts/` | Release packaging |

## Contributing

### Branches

- `dev` is the default branch. Open pull requests against it.
- `master` holds stable releases. Merge `dev` into it with a merge commit, not a squash, so that release history stays intact.

**NOTE: Do NOT open pull requests targeting `master` from feature branches. ALL feature branches get merged into `dev` first**

## Commit messages

Versions come from commit messages, using [semantic-release](https://semantic-release.gitbook.io/) with its default (Angular) convention.

| Commit | Release |
| ------ | ------- |
| `fix: ...` or `perf: ...` | patch |
| `feat: ...` | minor |
| Any commit with a `BREAKING CHANGE:` footer | major |
|`docs:`, `chore:`, `refactor:`, `test:` `ci:` | none |

The `feat!:` shorthand is not recognized; use the footer. A breaking change also moves a `0.x` version to `1.0.0`.

If you squash a pull request, the squash commit's message is the one that counts.

### Pipelines

| Workflow | Runs on | What it does |
| -------- | ------- | ------------ |
| `pr.yml` | Pull requests to `dev` or `master` | Builds the project |
| `prerelease.yml` | Pushes to `dev` | Builds, then publishes a GitHub prerelease such as `0.1.0-dev.1` |
| `release.yml` | Pushes to `master` | Builds, publishes a release, updates `CHANGELOG.md` and merges `master` back into `dev` |

### Release setup (maintainers)

`release.yml` writes to protected branches as a GitHub App. This is a one-time setup.

1. [Register a GitHub App](https://github.com/settings/apps/new). Turn the webhook off and grant these repository permissions: **Contents**, **Issues**, and **Pull Requests**, all read and write.
2. Generate a private key for the app, then install the app on this repository only.
3. Under **Settings > Secrets and variables > Actions**, add the variable `RELEASE_APP_CLIENT_ID` (the app's Client ID) and the secret `RELEASE_APP_PRIVATE_KEY` (the whole `.pem` file).
4. Under **Settings > Rules > Rulesets**, protect `dev` and `master`, and add the app to the bypass list. Do not add GitHub Actions to that list, so that prereleases cannot write to protected branches.