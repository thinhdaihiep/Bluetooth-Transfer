# RFCOMM Lifecycle Review Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [x]`) syntax for tracking.

**Goal:** Make receiver startup transactional and dispose all RFCOMM resources on failure and shutdown.

**Architecture:** Keep `BluetoothReceiveService` as the owner of provider and listener. Create resources in locals, bind and advertise before publishing them to fields, rollback partial initialization on exceptions, stop provider advertising, and dispose the listener during shutdown.

**Tech Stack:** C# 13, .NET 9 WPF, Windows RFCOMM APIs.

**Spec:** `docs/superpowers/specs/2026-12-14-rfcomm-lifecycle-design.md`

## Global Constraints

- Preserve `net9.0-windows10.0.19041.0` and the existing BFT1 protocol.
- Add no dependencies and make no UI behavior changes.
- Verify with `dotnet build BluetoothTransfer.csproj -c Release --no-restore` using workspace-local `DOTNET_CLI_HOME`.

## Review Focus

- Provider creation or bind failure must release every acquired resource and leave the service retryable.
- Advertising failure must stop advertising and dispose the listener, leaving no ready state.
- Dispose after successful startup must stop advertising and dispose the listener exactly once.
- Repeated StartAsync on an active listener must remain idempotent.
- Bluetooth transport behavior still needs validation on paired Windows devices; the build cannot prove radio interoperability.

---

### Task 1: Make receiver startup and shutdown transactional

**Files:**
- Modify: `BluetoothReceiveService.cs`

**Interfaces:**
- Preserve `StartAsync()` and `Dispose()` signatures.
- Preserve `StatusChanged` event semantics: report ready only after successful startup.

- [x] **Step 1: Create provider and listener in local variables; subscribe and bind them without assigning active instance fields.**
- [x] **Step 2: Start advertising, then publish both resources to the instance fields and raise the ready status.**
- [x] **Step 3: On any startup exception, stop advertising, unsubscribe and dispose the local listener, then rethrow the original exception.**
- [x] **Step 4: In Dispose, stop advertising and unsubscribe/dispose the listener; make cleanup idempotent.**
- [x] **Step 5: Run the Release build command from Global Constraints and confirm 0 warnings and 0 errors.**
