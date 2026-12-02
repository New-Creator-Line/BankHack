<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import { onSlideEnter, onSlideLeave, useNav, useSlideContext } from '@slidev/client'

const { $clicks } = useSlideContext()
const { isPrintMode } = useNav()

type AnimPhase = 'idle' | 'glide' | 'tap' | 'detail' | 'pii'

const phase = ref<AnimPhase>('idle')
const piiPulse = ref(false)
const timers: ReturnType<typeof setTimeout>[] = []

function clearTimers() {
  while (timers.length) {
    const id = timers.pop()
    if (id !== undefined) clearTimeout(id)
  }
}

function resetToTraces() {
  clearTimers()
  piiPulse.value = false
  phase.value = 'idle'
}

function runDrilldownSequence() {
  clearTimers()
  piiPulse.value = false
  phase.value = 'idle'

  // Allow initial (78%, 72%) position to paint before starting the 0-450ms glide
  requestAnimationFrame(() => {
    requestAnimationFrame(() => {
      phase.value = 'glide'
    })
  })

  // Phase 2 (450-650ms): cursor tap + expanding Malachite ripple at (48%, 23%)
  timers.push(
    setTimeout(() => {
      phase.value = 'tap'
    }, 450),
  )

  // Phase 3 (650-1050ms): crossfade + scale(0.985 -> 1) to trace detail
  timers.push(
    setTimeout(() => {
      phase.value = 'detail'
    }, 650),
  )
}

function showPiiMasked(withPulse: boolean) {
  clearTimers()
  phase.value = 'pii'
  if (withPulse) {
    piiPulse.value = false
    requestAnimationFrame(() => {
      piiPulse.value = true
    })
    timers.push(
      setTimeout(() => {
        piiPulse.value = false
      }, 950),
    )
  }
}

const activeStep = computed<0 | 1 | 2>(() => {
  if (isPrintMode.value) return 2
  const c = $clicks.value ?? 0
  if (c >= 2) return 2
  if (c >= 1) return 1
  return 0
})

const showTraces = computed(() => {
  if (isPrintMode.value) return false
  return phase.value === 'idle' || phase.value === 'glide' || phase.value === 'tap'
})

const showDetail = computed(() => {
  if (isPrintMode.value) return false
  return phase.value === 'detail'
})

const showPii = computed(() => {
  if (isPrintMode.value) return true
  return phase.value === 'pii'
})

const cursorVisible = computed(() => {
  if (isPrintMode.value) return false
  return phase.value === 'glide' || phase.value === 'tap'
})

const cursorAtTarget = computed(() => {
  return phase.value === 'glide' || phase.value === 'tap' || phase.value === 'detail'
})

const cursorTapped = computed(() => phase.value === 'tap')

const captionText = computed(() => {
  if (showPii.value) return 'Zero-PII до LLM: [CARD_1], [PHONE_1], [ACCOUNT_1]'
  if (showDetail.value) return 'Детализация трейса: инструменты и скор судьи'
  return 'Живые трейсы Langfuse: список диалогов'
})

watch(
  activeStep,
  (next, prev) => {
    if (isPrintMode.value) {
      clearTimers()
      phase.value = 'pii'
      return
    }
    if (next === 0) {
      resetToTraces()
    } else if (next === 1) {
      if (prev === 0) {
        runDrilldownSequence()
      } else {
        clearTimers()
        piiPulse.value = false
        phase.value = 'detail'
      }
    } else {
      showPiiMasked(prev === 1)
    }
  },
  { immediate: true },
)

onSlideEnter(() => {
  if (isPrintMode.value || activeStep.value === 2) {
    clearTimers()
    phase.value = 'pii'
  } else if (activeStep.value === 1) {
    clearTimers()
    phase.value = 'detail'
  } else {
    resetToTraces()
  }
})

onSlideLeave(() => {
  resetToTraces()
})

onBeforeUnmount(() => {
  clearTimers()
})
</script>

<template>
  <div class="sl-enter-up sl-d1 sl-callout sl-border-beam p-3.5 flex flex-col gap-2.5">
    <div class="flex items-center justify-between gap-2">
      <span class="text-[11px] font-extrabold text-[#1F1F22] leading-tight whitespace-nowrap transition-opacity duration-300">
        {{ captionText }}
      </span>
      <div class="flex items-center gap-1.5 shrink-0">
        <div class="flex items-center gap-1" aria-hidden="true">
          <span
            v-for="idx in [0, 1, 2]"
            :key="idx"
            class="w-1.5 h-1.5 rounded-full transition-all duration-300"
            :class="activeStep === idx ? 'bg-[#0E7683] scale-110' : 'bg-[#DCE0EC]'"
          />
        </div>
        <span class="sl-badge sl-badge-green shrink-0">Langfuse</span>
      </div>
    </div>

    <div
      class="relative h-[238px] w-full rounded-lg border bg-white p-1.5 flex items-center justify-center overflow-hidden transition-colors duration-300"
      :class="[
        showPii ? 'border-[#21A19A]/75' : 'border-[#DCE0EC]',
        piiPulse ? 'lf-pii-pulse' : '',
      ]"
    >
      <!-- State 0: Traces list -->
      <img
        src="/assets/el_langfuse_traces.png"
        alt="Живые трейсы Langfuse: список диалогов"
        class="lf-layer max-h-full max-w-full object-contain rounded select-none pointer-events-none"
        :class="showTraces ? 'lf-layer-in' : 'lf-layer-out'"
        draggable="false"
      />

      <!-- State 1: Trace detail (tool spans & llm_as_a_judge) -->
      <img
        src="/assets/el_langfuse_trace_detail.png"
        alt="Детализация трейса: инструменты и скор судьи"
        class="lf-layer max-h-full max-w-full object-contain rounded select-none pointer-events-none"
        :class="showDetail ? 'lf-layer-in' : 'lf-layer-out'"
        draggable="false"
      />

      <!-- State 2: Zero-PII masked input trace -->
      <img
        src="/assets/el_langfuse_pii_masked.png"
        alt="Zero-PII до LLM: [CARD_1], [PHONE_1], [ACCOUNT_1]"
        class="lf-layer max-h-full max-w-full object-contain rounded select-none pointer-events-none"
        :class="showPii ? 'lf-layer-in' : 'lf-layer-out'"
        draggable="false"
      />

      <!-- Phase 2: Expanding Malachite click ripple at (48%, 23%) -->
      <div
        v-if="!isPrintMode && phase === 'tap'"
        class="lf-ripple pointer-events-none"
        aria-hidden="true"
      />

      <!-- Phase 1 & 2: Crisp monochrome SVG mouse cursor -->
      <div
        v-if="!isPrintMode"
        class="lf-cursor pointer-events-none"
        :class="{
          'lf-cursor-visible': cursorVisible,
          'lf-cursor-at-target': cursorAtTarget,
          'lf-cursor-tap': cursorTapped,
        }"
        aria-hidden="true"
      >
        <svg width="22" height="22" viewBox="0 0 24 24" fill="none">
          <path
            d="M4.5 3.5L11 20.5L13.8 13.8L20.5 11L4.5 3.5Z"
            fill="#FFFFFF"
            stroke="#1C1D1F"
            stroke-width="1.75"
            stroke-linejoin="round"
          />
        </svg>
      </div>
    </div>
  </div>
</template>

<style scoped>
.lf-layer {
  position: absolute;
  inset: 6px;
  margin: auto;
  transition:
    opacity 400ms cubic-bezier(0.22, 1, 0.36, 1),
    transform 400ms cubic-bezier(0.22, 1, 0.36, 1);
}

.lf-layer-in {
  opacity: 1;
  transform: scale(1);
}

.lf-layer-out {
  opacity: 0;
  transform: scale(0.985);
}

.lf-pii-pulse {
  animation: lf-malachite-pulse 900ms cubic-bezier(0.22, 1, 0.36, 1) forwards;
}

@keyframes lf-malachite-pulse {
  0% {
    box-shadow: 0 0 0 0 rgba(33, 161, 154, 0.38);
  }
  55% {
    box-shadow: 0 0 0 6px rgba(33, 161, 154, 0.14);
  }
  100% {
    box-shadow: 0 0 0 0 rgba(33, 161, 154, 0);
  }
}

.lf-cursor {
  position: absolute;
  left: 78%;
  top: 72%;
  z-index: 20;
  opacity: 0;
  transform: translate(-3px, -3px) scale(1);
  filter: drop-shadow(0 3px 6px rgba(15, 23, 42, 0.22));
  transition:
    left 450ms cubic-bezier(0.22, 1, 0.36, 1),
    top 450ms cubic-bezier(0.22, 1, 0.36, 1),
    transform 160ms cubic-bezier(0.22, 1, 0.36, 1),
    opacity 180ms ease;
}

.lf-cursor-visible {
  opacity: 1;
}

.lf-cursor-at-target {
  left: 48%;
  top: 23%;
}

.lf-cursor-tap {
  transform: translate(-3px, -3px) scale(0.88);
}

.lf-ripple {
  position: absolute;
  left: 48%;
  top: 23%;
  width: 14px;
  height: 14px;
  border-radius: 9999px;
  border: 2px solid #0E7683;
  background: rgba(33, 161, 154, 0.2);
  transform: translate(-50%, -50%) scale(0.5);
  z-index: 15;
  animation: lf-click-ripple 380ms cubic-bezier(0.22, 1, 0.36, 1) forwards;
}

@keyframes lf-click-ripple {
  0% {
    opacity: 0.95;
    transform: translate(-50%, -50%) scale(0.5);
  }
  100% {
    opacity: 0;
    transform: translate(-50%, -50%) scale(3);
  }
}
</style>
