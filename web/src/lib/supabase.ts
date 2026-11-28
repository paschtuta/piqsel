import { createClient } from '@supabase/supabase-js';

// The URL and publishable (anon) key are public by design: every visitor's browser needs them.
// The database's row level security policies are what keep data safe.
const url = import.meta.env.VITE_SUPABASE_URL as string;
const key = import.meta.env.VITE_SUPABASE_ANON_KEY as string;

export const configured = Boolean(url && key);
export const supabase = createClient(url || 'http://localhost', key || 'missing', {
  auth: { persistSession: true, autoRefreshToken: true, detectSessionInUrl: true },
});

export type Profile = {
  id: string;
  username: string;
  display_name: string | null;
  bio: string | null;
  avatar_path: string | null;
  is_admin: boolean;
  follower_count: number;
  following_count: number;
  post_count: number;
  username_changed_at: string;
  created_at: string;
};

export type Author = Pick<Profile, 'username' | 'display_name' | 'avatar_path'>;

export type Post = {
  id: string;
  user_id: string;
  title: string;
  description: string | null;
  image_path: string;
  thumb_path: string;
  width: number;
  height: number;
  original_width: number | null;
  original_height: number | null;
  status: 'public' | 'hidden' | 'removed';
  like_count: number;
  comment_count: number;
  report_count: number;
  created_at: string;
  author: Author;
};

export type Comment = {
  id: string;
  post_id: string;
  user_id: string;
  body: string;
  created_at: string;
  author: Author;
};

export const POST_FIELDS =
  'id,user_id,title,description,image_path,thumb_path,width,height,original_width,original_height,status,like_count,comment_count,report_count,created_at,author:profiles!posts_user_id_fkey(username,display_name,avatar_path)';

export function publicUrl(bucket: 'posts' | 'avatars', path: string | null | undefined): string | null {
  if (!path) return null;
  return supabase.storage.from(bucket).getPublicUrl(path).data.publicUrl;
}

/** Turns database error codes raised by our SQL functions into readable messages. */
export function friendlyError(error: unknown): string {
  const message = (error as { message?: string })?.message ?? String(error);
  if (message.includes('USERNAME_TAKEN') || message.includes('Database error saving new user'))
    return 'That username is taken or not allowed.';
  if (message.includes('USERNAME_COOLDOWN')) return 'You can change your username once every 7 days.';
  if (message.includes('RATE_LIMIT_COMMENTS')) return "You're commenting a lot. Take a short break and try again.";
  if (message.includes('RATE_LIMIT_POSTS')) return "You've reached today's posting limit.";
  if (message.includes('Invalid login credentials')) return 'Wrong email or password.';
  if (message.includes('Email not confirmed')) return 'Please confirm your email first. Check your inbox.';
  if (message.includes('User already registered')) return 'An account with this email already exists.';
  if (message.includes('duplicate key')) return 'Already done.';
  return message;
}
