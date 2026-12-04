import type { ReactNode } from 'react';

/** Небольшой набор линейных значков (16×16): цвет берут у текста, отдельный шрифт значков не нужен. */
function Icon({ children, size = 16 }: { children: ReactNode; size?: number }) {
  return (
    <svg className="icon" width={size} height={size} viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.4"
      strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      {children}
    </svg>
  );
}

export const IconFleet = () => <Icon><rect x="2" y="2.5" width="12" height="3" rx="0.8" /><rect x="2" y="6.5" width="12" height="3" rx="0.8" /><rect x="2" y="10.5" width="12" height="3" rx="0.8" /></Icon>;
export const IconMain = () => <Icon><rect x="2" y="2" width="5" height="5" rx="1" /><rect x="9" y="2" width="5" height="3" rx="1" /><rect x="2" y="9" width="5" height="5" rx="1" /><rect x="9" y="7" width="5" height="7" rx="1" /></Icon>;
export const IconPlus = () => <Icon><path d="M8 3v10M3 8h10" /></Icon>;
export const IconGear = () => <Icon><circle cx="8" cy="8" r="2.2" /><path d="M8 1.8v1.6M8 12.6v1.6M1.8 8h1.6M12.6 8h1.6M3.6 3.6l1.1 1.1M11.3 11.3l1.1 1.1M3.6 12.4l1.1-1.1M11.3 4.7l1.1-1.1" /></Icon>;
export const IconPalette = () => <Icon><path d="M8 2a6 6 0 1 0 0 12c1 0 1.4-.6 1.1-1.3-.4-.9.1-1.7 1-1.7H12a2 2 0 0 0 2-2c0-3-2.7-7-6-7Z" /><circle cx="5" cy="7" r=".6" /><circle cx="8" cy="5" r=".6" /><circle cx="11" cy="7" r=".6" /></Icon>;
export const IconBug = () => <Icon><path d="M5.5 5.5a2.5 2.5 0 0 1 5 0V10a2.5 2.5 0 0 1-5 0V5.5ZM2 8h3.5M10.5 8H14M3 4.5l2.2 1.6M13 4.5l-2.2 1.6M3 12l2.2-1.5M13 12l-2.2-1.5" /></Icon>;
export const IconPin = () => <Icon><path d="M9.5 2.2 13.8 6.5l-1.6.4-2.4 2.4.2 2.2-.9.9-2.6-2.6-3.3 3.3M6.4 9.3 3 5.9l.9-.9 2.2.2 2.4-2.4.4-1.6" /></Icon>;
export const IconEdit = () => <Icon><path d="M2.5 13.5l.6-2.9 7.7-7.7a1.4 1.4 0 0 1 2 0l.3.3a1.4 1.4 0 0 1 0 2l-7.7 7.7-2.9.6Z" /></Icon>;
export const IconDots = () => <Icon><circle cx="3.5" cy="8" r=".9" /><circle cx="8" cy="8" r=".9" /><circle cx="12.5" cy="8" r=".9" /></Icon>;
export const IconChevronsRight = () => <Icon><path d="M4 3.5 8.5 8 4 12.5M9 3.5 13.5 8 9 12.5" /></Icon>;
export const IconChevronsLeft = () => <Icon><path d="M12 3.5 7.5 8 12 12.5M7 3.5 2.5 8 7 12.5" /></Icon>;
export const IconExternal = () => <Icon><path d="M9 2.5h4.5V7M13.5 2.5 7.5 8.5M12 9.5v3a1 1 0 0 1-1 1h-7a1 1 0 0 1-1-1v-7a1 1 0 0 1 1-1h3" /></Icon>;
export const IconTrash = () => <Icon><path d="M3 4.5h10M6.5 4.5V3h3v1.5M4.5 4.5l.6 8.5h5.8l.6-8.5" /></Icon>;
export const IconInfo = () => <Icon><circle cx="8" cy="8" r="6" /><path d="M8 7.2v3.6M8 5.2v.1" /></Icon>;
