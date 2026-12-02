<script setup lang="ts">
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
      <!-- Outer soft geometric halo -->
      <circle cx="120" cy="128" r="88" stroke="currentColor" stroke-width="1.25" stroke-dasharray="6 6" stroke-opacity="0.45" />
      <!-- Antenna -->
      <line x1="120" y1="26" x2="120" y2="52" stroke="currentColor" stroke-width="3" stroke-linecap="round" />
      <circle cx="120" cy="22" r="7" fill="currentColor" fill-opacity="0.16" stroke="currentColor" stroke-width="2.5" />
      <!-- Robot Head -->
      <rect x="48" y="52" width="144" height="112" rx="32" fill="currentColor" fill-opacity="0.08" stroke="currentColor" stroke-width="3" />
      <!-- Inner Visor -->
      <rect x="68" y="76" width="104" height="52" rx="18" fill="currentColor" fill-opacity="0.12" stroke="currentColor" stroke-width="2.2" />
      <!-- Eyes -->
      <circle cx="96" cy="102" r="9" fill="currentColor" fill-opacity="0.85" />
      <circle cx="144" cy="102" r="9" fill="currentColor" fill-opacity="0.85" />
      <!-- Subtle smile / voice wave -->
      <path d="M96 144C104 150 136 150 144 144" stroke="currentColor" stroke-width="2.5" stroke-linecap="round" />
      <!-- Side audio sensors -->
      <rect x="30" y="88" width="12" height="40" rx="6" fill="currentColor" fill-opacity="0.18" stroke="currentColor" stroke-width="2.2" />
      <rect x="198" y="88" width="12" height="40" rx="6" fill="currentColor" fill-opacity="0.18" stroke="currentColor" stroke-width="2.2" />
      <!-- Base / Shoulders -->
      <path d="M68 194C68 179.641 79.6406 168 94 168H146C160.359 168 172 179.641 172 194" stroke="currentColor" stroke-width="3" stroke-linecap="round" />
      <path d="M92 188H148" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-opacity="0.55" />
    </svg>
  </div>
</template>

<studio lang="yaml">
description: Декоративный векторный силуэт AI-робота для фона слайда
category: Background Vectors
snippet: |
  <v-drag pos="680,260,260,_">
    <BgRobot :size="240" :opacity="0.09" :rotate="-10" />
  </v-drag>
preview: <BgRobot :size="96" :opacity="0.55" :rotate="-8" />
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
