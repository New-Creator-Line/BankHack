<script setup lang="ts">
import { computed } from 'vue'

withDefaults(
  defineProps<{
    color?: string
    opacity?: number
    rotate?: number
    size?: number
  }>(),
  {
    color: '#21A038',
    opacity: 0.08,
    rotate: -12,
    size: 320,
  },
)

const uid = computed(() => Math.random().toString(36).slice(2, 8))
</script>

<template>
  <div
    class="inline-flex items-center justify-center select-none"
    :style="{
      width: `${size}px`,
      height: `${size}px`,
      opacity,
      transform: `rotate(${rotate}deg)`,
      color,
    }"
  >
    <svg
      viewBox="0 0 240 240"
      fill="none"
      xmlns="http://www.w3.org/2000/svg"
      class="w-full h-full"
      style="pointer-events: none;"
    >
      <defs>
        <radialGradient :id="`glow-${uid}`" cx="50%" cy="50%" r="50%">
          <stop offset="0%" stop-color="currentColor" stop-opacity="0.55" />
          <stop offset="55%" stop-color="#0095B6" stop-opacity="0.22" />
          <stop offset="100%" stop-color="currentColor" stop-opacity="0" />
        </radialGradient>
        <pattern :id="`dots-${uid}`" x="0" y="0" width="20" height="20" patternUnits="userSpaceOnUse">
          <circle cx="10" cy="10" r="1.8" fill="currentColor" fill-opacity="0.65" />
        </pattern>
      </defs>
      <!-- Radial atmospheric glow -->
      <circle cx="120" cy="120" r="112" :fill="`url(#glow-${uid})`" />
      <!-- Subtle dot grid masked in soft circle -->
      <circle cx="120" cy="120" r="98" :fill="`url(#dots-${uid})`" />
    </svg>
  </div>
</template>

<studio lang="yaml">
description: Декоративное радиальное свечение с точечной сеткой для фона
category: Background Vectors
snippet: |
  <v-drag pos="680,260,260,_">
    <BgGridGlow :size="260" :opacity="0.14" :rotate="0" />
  </v-drag>
preview: <BgGridGlow :size="96" :opacity="0.65" :rotate="0" />
props:
  color:
    label: Цвет
    control: color
  opacity:
    label: Прозрачность
    control: number
  rotate:
    label: Поворот (deg)
    control: number
  size:
    label: Размер (px)
    control: number
</studio>
