<script setup lang="ts">
import { useNav } from '@slidev/client'

interface Props {
  photo?: string
  caption?: string
}

withDefaults(defineProps<Props>(), {
  photo: '/assets/team/team_group.jpg',
  caption: 'Создано с нуля за хакатон',
})

const { isPrintMode } = useNav()
</script>

<template>
  <div class="group-card-shell h-full w-full">
    <div
      class="group-float-inner"
      :class="{ 'group-print-freeze': isPrintMode }"
    >
      <article class="group-card" tabindex="0">
        <!-- Subtle Malachite Border Beam -->
        <div v-if="!isPrintMode" class="group-border-beam" aria-hidden="true" />
        <!-- Specular Diagonal Glass Sheen -->
        <div v-if="!isPrintMode" class="group-glass-sheen" aria-hidden="true" />

        <!-- Top Context Pill -->
        <div class="group-top-row">
          <span class="group-eyebrow-pill">
            <span class="group-live-dot" aria-hidden="true" />
            <span>Space Hackathon · Минск</span>
          </span>
        </div>

        <!-- Malachite-Framed Group Photo -->
        <div class="group-photo-frame">
          <img
            :src="photo"
            alt="Команда проекта"
            class="group-photo-img"
          />
        </div>

        <!-- Clean Bottom Caption -->
        <div class="group-caption-wrap">
          <p class="group-caption">{{ caption }}</p>
          <p class="group-subcaption">От идеи до работающего продукта</p>
        </div>
      </article>
    </div>
  </div>
</template>

<style scoped>
:global([data-drag-id]:has(.group-card:hover)),
:global([data-drag-id]:has(.group-card:focus-within)) {
  z-index: 200 !important;
}

.group-card-shell {
  position: relative;
}

.group-float-inner {
  width: 100%;
  height: 100%;
  will-change: transform;
  transform-origin: 50% 50%;
  animation: group-float 8.6s cubic-bezier(0.45, 0.05, 0.55, 0.95) -1.8s infinite;
}

.group-float-inner:hover,
.group-float-inner:focus-within {
  animation-play-state: paused;
}

@keyframes group-float {
  0%, 100% { transform: translate3d(0px, 0px, 0) rotate(0deg); }
  28%      { transform: translate3d(-2.5px, -6px, 0) rotate(-0.35deg); }
  58%      { transform: translate3d(2px, 5px, 0) rotate(0.3deg); }
  82%      { transform: translate3d(1.5px, -2px, 0) rotate(-0.15deg); }
}

.group-card {
  position: relative;
  width: 100%;
  height: 100%;
  border-radius: 18px;
  padding: 14px 14px 16px;
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  overflow: hidden;
  background: rgba(255, 255, 255, 0.86);
  backdrop-filter: blur(14px);
  -webkit-backdrop-filter: blur(14px);
  border: 1px solid rgba(14, 118, 131, 0.18);
  box-shadow:
    0 6px 22px rgba(0, 94, 127, 0.08),
    0 1px 4px rgba(24, 39, 51, 0.05),
    inset 0 1px 0 rgba(255, 255, 255, 0.9);
  transition:
    transform 280ms cubic-bezier(0.22, 1, 0.36, 1),
    box-shadow 280ms ease,
    border-color 280ms ease;
  outline: none;
}

.group-card:hover,
.group-card:focus-visible {
  transform: translateY(-4px) scale(1.012);
  border-color: rgba(33, 161, 154, 0.48);
  box-shadow:
    0 18px 36px -8px rgba(0, 94, 127, 0.18),
    0 6px 16px -4px rgba(17, 191, 106, 0.12),
    inset 0 1px 0 rgba(255, 255, 255, 0.96);
}

/* Malachite Border Beam */
.group-border-beam {
  pointer-events: none;
  position: absolute;
  inset: 0;
  border-radius: inherit;
  padding: 1.5px;
  -webkit-mask:
    linear-gradient(#fff 0 0) content-box,
    linear-gradient(#fff 0 0);
  -webkit-mask-composite: xor;
  mask:
    linear-gradient(#fff 0 0) content-box,
    linear-gradient(#fff 0 0);
  mask-composite: exclude;
  opacity: 0.52;
  transition: opacity 260ms ease;
}

.group-card:hover .group-border-beam {
  opacity: 0.95;
}

.group-border-beam::after {
  content: '';
  position: absolute;
  width: 130px;
  aspect-ratio: 1;
  background: linear-gradient(to left, #11bf6a, #21a19a, #005e7f, transparent);
  offset-anchor: 90% 50%;
  offset-path: rect(0 auto auto 0 round 18px);
  animation: group-beam-orbit 10.5s linear -3s infinite;
}

@keyframes group-beam-orbit {
  to { offset-distance: 100%; }
}

/* Subtle Diagonal Glass Sheen */
.group-glass-sheen {
  pointer-events: none;
  position: absolute;
  inset: -40% -80%;
  background: linear-gradient(
    115deg,
    transparent 42%,
    rgba(255, 255, 255, 0.52) 49%,
    rgba(33, 161, 154, 0.08) 52%,
    transparent 58%
  );
  transform: translateX(-60%);
  animation: group-sheen-sweep 11s ease-in-out -4s infinite;
}

@keyframes group-sheen-sweep {
  0%, 72%   { transform: translateX(-60%); opacity: 0; }
  80%       { opacity: 1; }
  94%, 100% { transform: translateX(65%); opacity: 0; }
}

.group-top-row {
  width: 100%;
  display: flex;
  justify-content: center;
}

.group-eyebrow-pill {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  padding: 4px 12px;
  border-radius: 999px;
  font-size: 10.5px;
  font-weight: 600;
  color: #0e7683;
  background: rgba(14, 118, 131, 0.09);
  border: 1px solid rgba(14, 118, 131, 0.2);
}

.group-live-dot {
  width: 6px;
  height: 6px;
  border-radius: 999px;
  background: #11bf6a;
  box-shadow: 0 0 0 3px rgba(17, 191, 106, 0.18);
}

.group-photo-frame {
  width: 100%;
  flex: 1;
  min-height: 0;
  max-height: 356px;
  border-radius: 14px;
  padding: 2px;
  background: linear-gradient(135deg, #005e7f 0%, #0e7683 55%, #21a19a 100%);
  box-shadow: 0 8px 20px -6px rgba(0, 94, 127, 0.24);
  overflow: hidden;
}

.group-photo-img {
  width: 100%;
  height: 100%;
  object-fit: cover;
  object-position: center 45%;
  border-radius: 12px;
  display: block;
  background: #f5f8fc;
}

.group-caption-wrap {
  width: 100%;
  text-align: center;
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 3px;
}

.group-caption {
  margin: 0;
  font-family: var(--font-display, 'SBSansDisplay', sans-serif);
  font-size: 16px;
  font-weight: 700;
  line-height: 1.25;
  color: var(--text-primary, #1f1f22);
}

.group-subcaption {
  margin: 0;
  font-size: 11.5px;
  font-weight: 500;
  line-height: 1.3;
  color: var(--text-secondary, #4a5058);
}

.group-print-freeze,
.group-print-freeze .group-card {
  animation: none !important;
  transform: none !important;
  transition: none !important;
}

@media print, (prefers-reduced-motion: reduce) {
  .group-float-inner,
  .group-border-beam::after,
  .group-glass-sheen {
    animation: none !important;
    transform: none !important;
  }
  .group-glass-sheen,
  .group-border-beam {
    display: none !important;
  }
}
</style>
