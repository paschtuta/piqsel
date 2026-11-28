import type { Session } from '@supabase/supabase-js';
import { supabase, type Profile } from './supabase';

/** Signed-in user and their profile, shared by every page. */
class SessionState {
  session = $state<Session | null>(null);
  profile = $state<Profile | null>(null);
  ready = $state(false);

  get userId(): string | null {
    return this.session?.user.id ?? null;
  }

  async init() {
    const { data } = await supabase.auth.getSession();
    this.session = data.session;
    await this.loadProfile();
    this.ready = true;
    supabase.auth.onAuthStateChange((_event, session) => {
      const changed = session?.user.id !== this.session?.user.id;
      this.session = session;
      if (changed) void this.loadProfile();
    });
  }

  async loadProfile() {
    if (!this.session) {
      this.profile = null;
      return;
    }
    const { data } = await supabase.from('profiles').select('*').eq('id', this.session.user.id).maybeSingle();
    this.profile = data as Profile | null;
  }

  async signOut() {
    await supabase.auth.signOut();
    this.session = null;
    this.profile = null;
  }
}

export const session = new SessionState();
