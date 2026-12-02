<script setup lang="ts">
import { useId } from 'vue'

withDefaults(
  defineProps<{
    duration?: number
    delay?: number
  }>(),
  {
    duration: 1.8,
    delay: 0,
  },
)

const gradId = useId()
</script>

<template>
  <svg
    class="w-full max-w-[64px] h-5 overflow-visible"
    viewBox="0 0 64 20"
    fill="none"
    xmlns="http://www.w3.org/2000/svg"
    aria-hidden="true"
  >
    <defs>
      <linearGradient :id="gradId" x1="0" y1="10" x2="58" y2="10" gradientUnits="userSpaceOnUse">
        <stop offset="0%" stop-color="#21A038" stop-opacity="0" />
        <stop offset="45%" stop-color="#21A038" stop-opacity="1" />
        <stop offset="85%" stop-color="#0095B6" stop-opacity="1" />
        <stop offset="100%" stop-color="#0095B6" stop-opacity="0" />
      </linearGradient>
    </defs>

    <!-- Crisp static guide track -->
    <line
      x1="4"
      y1="10"
      x2="56"
      y2="10"
      stroke="#CBD5E1"
      stroke-width="2"
      stroke-linecap="round"
    />

    <!-- Animated flowing gradient pulse -->
    <line
      x1="4"
      y1="10"
      x2="56"
      y2="10"
      :stroke="`url(#${gradId})`"
      stroke-width="2.5"
      stroke-linecap="round"
      class="sl-beam-pulse"
      :style="{
        animationDuration: `${duration}s`,
        animationDelay: `${delay}s`,
      }"
    />

    <!-- Arrowhead -->
    <polyline
      points="50 5 57 10 50 15"
      stroke="#0095B6"
      stroke-width="2.2"
      stroke-linecap="round"
      stroke-linejoin="round"
    />
  </svg>
</template>

<style scoped>
.sl-beam-pulse {
  stroke-dasharray: 22 44;
  stroke-dashoffset: 66;
  animation-name: slBeamFlow;
  animation-timing-function: linear;
  animation-iteration-count: infinite;
}

@keyframes slBeamFlow {
  0% {
    stroke-dashoffset: 66;
  }
  100% {
    stroke-dashoffset: 0;
  }
}
</style>
