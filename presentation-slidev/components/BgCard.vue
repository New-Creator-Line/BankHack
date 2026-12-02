<script setup lang="ts">
withDefaults(
  defineProps<{
    color?: string
    opacity?: number
    rotate?: number
    size?: number
  }>(),
  {
    color: '#0E7683',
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
      <!-- Back stacked card -->
      <rect
        x="34"
        y="46"
        width="172"
        height="112"
        rx="18"
        transform="rotate(-7 120 102)"
        fill="currentColor"
        fill-opacity="0.05"
        stroke="currentColor"
        stroke-width="1.75"
        stroke-opacity="0.45"
      />
      <!-- Front business card -->
      <rect
        x="28"
        y="66"
        width="184"
        height="118"
        rx="20"
        fill="currentColor"
        fill-opacity="0.1"
        stroke="currentColor"
        stroke-width="3"
      />
      <!-- Magnetic / accent stripe -->
      <line x1="28" y1="98" x2="212" y2="98" stroke="currentColor" stroke-width="2" stroke-opacity="0.35" />
      <!-- EMV Chip -->
      <rect x="48" y="114" width="34" height="26" rx="6" fill="currentColor" fill-opacity="0.18" stroke="currentColor" stroke-width="2" />
      <line x1="65" y1="114" x2="65" y2="140" stroke="currentColor" stroke-width="1.5" stroke-opacity="0.6" />
      <line x1="48" y1="127" x2="82" y2="127" stroke="currentColor" stroke-width="1.5" stroke-opacity="0.6" />
      <!-- Contactless waves -->
      <path d="M174 118C179 123 179 131 174 136" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" />
      <path d="M183 113C191 121 191 133 183 141" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-opacity="0.7" />
      <!-- Card number placeholders -->
      <rect x="48" y="156" width="32" height="6" rx="3" fill="currentColor" fill-opacity="0.55" />
      <rect x="88" y="156" width="32" height="6" rx="3" fill="currentColor" fill-opacity="0.55" />
      <rect x="128" y="156" width="32" height="6" rx="3" fill="currentColor" fill-opacity="0.55" />
      <rect x="168" y="156" width="24" height="6" rx="3" fill="currentColor" fill-opacity="0.85" />
    </svg>
  </div>
</template>

<studio lang="yaml">
description: Декоративный векторный силуэт бизнес-карты с чипом и NFC
category: Background Vectors
snippet: |
  <v-drag pos="680,260,260,_">
    <BgCard :size="240" :opacity="0.08" :rotate="-12" />
  </v-drag>
preview: <BgCard :size="96" :opacity="0.55" :rotate="-8" />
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
