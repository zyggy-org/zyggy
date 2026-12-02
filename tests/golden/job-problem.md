---
agent: shop-debugger
allowed_tools: [Read, Grep, Glob, Edit, Write, Bash(zyggy recall *)]
attempt: 1
created: 2026-11-30T09:00:00Z
description: Checkout total wrong after coupon
from: central
id: 01M8PF0000QJMS6AKNS351RKK9
key_id: acme/1
kind: problem
max_turns: 40
priority: normal
project: shop
schema: 1
sig: hmac-sha256:e42c01647bee29c2a75eebc0f9c6ac52328f01788facc371a11d41b094c6c495
tenant: acme
timeout_minutes: 60
to: home-laptop
type: job
worktree: true
---
The checkout total is wrong after a coupon is applied.
Steps: add two items, apply SAVE10, the total drops by 20.
