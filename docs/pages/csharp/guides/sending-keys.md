---
port: csharp
route: guides/sending-keys
title: Sending keys
description: Send text and named keys, then wait for the result.
sidebar:
  label: Sending keys
  group: Guides
  order: 4
tableOfContents: true
---

`Pane.SendTextAsync` types text into the pane and then presses `Enter`, unless
`enter` is `false`. Pass it a cancellation token. The complete program sends
its command and the `Enter` key in one call, then waits for the output before
treating the task as done.

## Run the complete program

[Capture pane output](../../examples/capture-pane-output/) supplies the full
C# program, imports, project setup and run command. It starts a private
server, sends a command, checks a complete output line and cleans up.

## Literal text, key names, and whether Enter follows

Choose the method and options for the input you mean to send. Literal text
still goes to an application: a shell interprets its quoting, expansions and
commands. Key-name handling and shell interpretation are separate concerns.

## The race you can't see from the call site

A successful send means tmux accepted input. The pane's program may still be
starting or processing that input. Wait for the state the next operation needs.
Terminal echo alone does not prove command completion.

The complete program repeats `Pane.CaptureAsync` until the pane shows the
whole line it expects. [Capturing output](../capturing-output/) explains that
wait and what the program does when tmux cannot be stopped.

## Where to go next

[Capturing output](../capturing-output/) covers the output side.
[Attaching to tmux](../attaching-to-tmux/) connects to a server you already own.
